using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Common;
using SchoolMS.Application.Fees;
using SchoolMS.Application.Security;
using SchoolMS.Application.Students;
using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Fees;
using SchoolMS.Domain.Students;
using SchoolMS.Tests.TestSupport;

namespace SchoolMS.Tests.Fees;

public class FeeTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly DateOnly Nov = new(2026, 11, 1), Dec = new(2026, 12, 1), Apr = new(2026, 4, 1), Oct = new(2026, 10, 1);

    /// <summary>Session 2026-27, Class 1 A and Class 2 A, heads Tuition (monthly, sibling), Admission (one-time), Exam (October). Today is 18 Dec 2026.</summary>
    private sealed record World(TestFactory F, Guid Session, Guid C1, Guid C1A, Guid C2, Guid C2A, Guid Tuition, Guid Admission, Guid Exam)
    {
        public async Task<Guid> AdmitAsync(string name, string mobile, Guid section, DateOnly? dob = null, DateOnly? admitted = null, Guid? family = null) =>
            await Services.Students(F).AdmitAsync(new AdmissionModel
            {
                SessionId = Session, SectionId = section, ExistingFamilyId = family,
                Student = new StudentEditModel { FullName = name, FatherName = "Tariq", Gender = Gender.Male, DateOfBirth = dob, AdmissionDate = admitted ?? new(2025, 1, 1) },
                Guardian = new GuardianModel { Name = "Tariq", Relation = "Father", Mobile = mobile },
            });

        public Task<GenerateResult> GenerateAsync(DateOnly month) => Services.Vouchers(F).GenerateAsync(new GenerateRequest(Session, month));

        public Task<Guid> PayAsync(Guid student, decimal amount, DateOnly date, bool family = false, bool waive = false) =>
            Services.Collection(F).CollectAsync(new PaymentRequest { StudentId = student, Amount = amount, Date = date, Family = family, WaiveFine = waive });

        public Task<decimal> BalanceAsync(Guid student) => Services.Balance(F).GetOutstandingAsync(student);

        public async Task<FeeVoucher> VoucherAsync(Guid student, DateOnly month)
        {
            await using var db = F.CreateDb();
            return await db.FeeVouchers.AsNoTracking().Include(v => v.Lines).SingleAsync(v => v.StudentId == student && v.Month == month);
        }
    }

    private async Task<World> NewWorldAsync()
    {
        var clock = new FixedClock(new DateTime(2026, 12, 18, 5, 0, 0, DateTimeKind.Utc));
        var f = database.CreateFactory(await database.CreateSchoolAsync(), clock: clock);
        await using var db = f.CreateDb();
        var session = new AcademicSession { Name = "2026-27", StartDate = new(2026, 4, 1), EndDate = new(2027, 3, 31), IsActive = true };
        var c1 = new SchoolClass { Name = "Class 1", DisplayOrder = 1 };
        var c2 = new SchoolClass { Name = "Class 2", DisplayOrder = 2 };
        Section a1 = new() { Name = "A" }, a2 = new() { Name = "A" };
        c1.Sections.Add(a1); c2.Sections.Add(a2);
        var tuition = new FeeHead { Name = "Tuition Fee", Frequency = FeeFrequency.Monthly, SiblingDiscount = true, DisplayOrder = 1 };
        var admission = new FeeHead { Name = "Admission Fee", Frequency = FeeFrequency.OneTime, DisplayOrder = 2 };
        var exam = new FeeHead { Name = "Exam Fee", Frequency = FeeFrequency.CustomMonths, Months = "10", DisplayOrder = 3 };
        db.AcademicSessions.Add(session);
        db.Classes.AddRange(c1, c2);
        db.FeeHeads.AddRange(tuition, admission, exam);
        db.FeeStructures.AddRange(
            new FeeStructure { Session = session, Class = c1, FeeHead = tuition, Amount = 3000 },
            new FeeStructure { Session = session, Class = c1, FeeHead = admission, Amount = 5000 },
            new FeeStructure { Session = session, Class = c1, FeeHead = exam, Amount = 1000 },
            new FeeStructure { Session = session, Class = c2, FeeHead = tuition, Amount = 3500 });
        db.FeeSettings.Add(new FeeSettings { DueDay = 10, LateFineKind = LateFineKind.Fixed, LateFineAmount = 200, SecondChildPercent = 10, ThirdChildPercent = 20 });
        await db.SaveChangesAsync();
        return new World(f, session.Id, c1.Id, a1.Id, c2.Id, a2.Id, tuition.Id, admission.Id, exam.Id);
    }

    [Fact]
    public async Task Generation_applies_heads_concessions_and_the_sibling_rule()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C2A, dob: new(2017, 1, 1));
        var family = (await Services.Students(w.F).GetProfileAsync(ali)).FamilyId;
        var sara = await w.AdmitAsync("Sara", "0300-1000001", w.C1A, dob: new(2019, 1, 1), admitted: new(2026, 4, 5), family: family);
        await Services.FeeSetup(w.F).SaveConcessionAsync(new ConcessionModel
        {
            StudentId = sara, FeeHeadId = w.Tuition, Kind = ConcessionKind.Fixed, Value = 500, Reason = ConcessionReason.Orphan,
        });

        (await w.GenerateAsync(Apr)).Should().Be(new GenerateResult(2, 0, 0, 0));

        var a = await w.VoucherAsync(ali, Apr);
        a.Lines.Should().ContainSingle().Which.Net.Should().Be(3500, "the eldest child pays full tuition and was admitted before this session");
        a.VoucherNo.Should().MatchRegex(@"^2604-000\d$");
        a.DueDate.Should().Be(new DateOnly(2026, 4, 10));

        var s = await w.VoucherAsync(sara, Apr);
        var tuition = s.Lines.Single(l => l.FeeHeadId == w.Tuition);
        tuition.Discount.Should().Be(800, "Rs 500 concession + 10% second-child discount");
        tuition.Net.Should().Be(2200);
        s.Lines.Single(l => l.FeeHeadId == w.Admission).Net.Should().Be(5000);

        await w.GenerateAsync(Oct);
        var octLines = (await w.VoucherAsync(sara, Oct)).Lines;
        octLines.Should().Contain(l => l.FeeHeadId == w.Exam && l.Net == 1000);
        octLines.Should().NotContain(l => l.FeeHeadId == w.Admission, "one-time heads are billed once");
    }

    [Fact]
    public async Task Arrears_carry_forward_and_regeneration_is_idempotent()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        var bilal = await w.AdmitAsync("Bilal", "0300-1000002", w.C1A);
        await w.GenerateAsync(Nov);
        (await w.GenerateAsync(Dec)).Created.Should().Be(2);

        var dec = await w.VoucherAsync(ali, Dec);
        dec.Arrears.Should().Be(3000);
        (await w.BalanceAsync(ali)).Should().Be(6000, "arrears are shown on the voucher but billed only once");

        // Running it again changes nothing and keeps the numbers.
        (await w.GenerateAsync(Dec)).Should().Be(new GenerateResult(0, 2, 0, 0));
        (await w.VoucherAsync(ali, Dec)).VoucherNo.Should().Be(dec.VoucherNo);
        await using (var db = w.F.CreateDb()) (await db.FeeVouchers.CountAsync()).Should().Be(4);

        // Bilal pays November; a fee change then updates unpaid vouchers only.
        await w.PayAsync(bilal, 1000, new DateOnly(2026, 11, 8));
        await using (var db = w.F.CreateDb())
        {
            (await db.FeeStructures.SingleAsync(s => s.ClassId == w.C1 && s.FeeHeadId == w.Tuition)).Amount = 3200;
            await db.SaveChangesAsync();
        }
        (await w.GenerateAsync(Nov)).Should().Be(new GenerateResult(0, 1, 1, 0));
        (await w.VoucherAsync(bilal, Nov)).Lines.Sum(l => l.Net).Should().Be(3000, "a voucher with a payment is never touched");
        (await w.VoucherAsync(ali, Nov)).Lines.Sum(l => l.Net).Should().Be(3200);
    }

    [Fact]
    public async Task Partial_payment_is_allocated_oldest_first_with_a_late_fine()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        await w.GenerateAsync(Nov);
        await w.GenerateAsync(Dec);

        var account = await Services.Collection(w.F).GetAccountAsync(ali, false, new DateOnly(2026, 12, 5));
        account.Outstanding.Should().Be(6000);
        account.FineTotal.Should().Be(200, "only November is past its due date on 5 Dec");

        await w.PayAsync(ali, 4000, new DateOnly(2026, 12, 5));

        var nov = await w.VoucherAsync(ali, Nov);
        nov.Lines.Should().ContainSingle(l => l.Kind == VoucherLineKind.Fine && l.Net == 200);
        nov.Status.Should().Be(VoucherStatus.Paid, "3000 tuition + 200 fine come first");
        (await w.VoucherAsync(ali, Dec)).Status.Should().Be(VoucherStatus.PartiallyPaid);
        (await w.BalanceAsync(ali)).Should().Be(2200);

        // A second late payment does not fine November again; December is now late too.
        await w.PayAsync(ali, 1000, new DateOnly(2026, 12, 15));
        (await w.VoucherAsync(ali, Nov)).Lines.Count(l => l.Kind == VoucherLineKind.Fine).Should().Be(1);
        (await w.VoucherAsync(ali, Dec)).Lines.Should().ContainSingle(l => l.Kind == VoucherLineKind.Fine);
        (await w.BalanceAsync(ali)).Should().Be(1400);
    }

    [Fact]
    public async Task On_time_payment_has_no_fine_and_waiving_needs_permission()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        await w.GenerateAsync(Dec);
        await w.PayAsync(ali, 3000, new DateOnly(2026, 12, 10));
        (await w.VoucherAsync(ali, Dec)).Lines.Should().NotContain(l => l.Kind == VoucherLineKind.Fine);
        (await w.VoucherAsync(ali, Dec)).Status.Should().Be(VoucherStatus.Paid);

        var bilal = await w.AdmitAsync("Bilal", "0300-1000002", w.C1A);
        await w.GenerateAsync(Dec);
        w.F.User.AllPermissions = false;
        w.F.User.Permissions.UnionWith([Permissions.Fees.Collect, Permissions.Fees.View]);
        await FluentActions.Awaiting(() => w.PayAsync(bilal, 100, new DateOnly(2026, 12, 15), waive: true)).Should().ThrowAsync<ForbiddenException>();
        w.F.User.Permissions.Add(Permissions.Fees.Reverse);
        await w.PayAsync(bilal, 3000, new DateOnly(2026, 12, 15), waive: true);
        (await w.BalanceAsync(bilal)).Should().Be(0);
    }

    [Fact]
    public async Task Overpayment_and_future_dates_are_rejected()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        await w.GenerateAsync(Dec);
        await FluentActions.Awaiting(() => w.PayAsync(ali, 3001, new DateOnly(2026, 12, 1))).Should().ThrowAsync<BusinessRuleException>().WithMessage("*more than*");
        await FluentActions.Awaiting(() => w.PayAsync(ali, 100, new DateOnly(2026, 12, 19))).Should().ThrowAsync<BusinessRuleException>().WithMessage("*future*");
    }

    [Fact]
    public async Task Reversal_restores_the_balance_and_payments_cannot_be_edited()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        await w.GenerateAsync(Dec);
        var before = await w.BalanceAsync(ali);
        var paymentId = await w.PayAsync(ali, 2000, new DateOnly(2026, 12, 2));
        (await w.BalanceAsync(ali)).Should().Be(before - 2000);

        var svc = Services.Collection(w.F);
        await FluentActions.Awaiting(() => svc.ReverseAsync(paymentId, "")).Should().ThrowAsync<BusinessRuleException>();
        w.F.User.AllPermissions = false;
        w.F.User.Permissions.UnionWith([Permissions.Fees.Collect, Permissions.Fees.View]);
        await FluentActions.Awaiting(() => svc.ReverseAsync(paymentId, "Cheque bounced")).Should().ThrowAsync<ForbiddenException>();
        w.F.User.AllPermissions = true;

        await svc.ReverseAsync(paymentId, "Cheque bounced");
        (await w.BalanceAsync(ali)).Should().Be(before);
        (await w.VoucherAsync(ali, Dec)).Status.Should().Be(VoucherStatus.Unpaid);
        await FluentActions.Awaiting(() => svc.ReverseAsync(paymentId, "Cheque bounced")).Should().ThrowAsync<BusinessRuleException>();

        await using var db = w.F.CreateDb();
        (await db.AuditLogs.CountAsync(a => a.EntityName == nameof(Payment) && a.EntityId == paymentId)).Should().Be(2);
        var p = await db.Payments.SingleAsync(x => x.Id == paymentId);
        p.Amount = 1;
        await FluentActions.Awaiting(() => db.SaveChangesAsync()).Should().ThrowAsync<InvalidOperationException>().WithMessage("*cannot be edited*");
        db.ChangeTracker.Clear();
        db.Payments.Remove(await db.Payments.SingleAsync(x => x.Id == paymentId));
        await FluentActions.Awaiting(() => db.SaveChangesAsync()).Should().ThrowAsync<InvalidOperationException>().WithMessage("*cannot be deleted*");
    }

    [Fact]
    public async Task Family_payment_covers_siblings_oldest_dues_first()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C2A, dob: new(2017, 1, 1));
        var family = (await Services.Students(w.F).GetProfileAsync(ali)).FamilyId;
        var sara = await w.AdmitAsync("Sara", "0300-1000001", w.C1A, dob: new(2019, 1, 1), family: family);
        await w.GenerateAsync(Dec);

        var account = await Services.Collection(w.F).GetAccountAsync(ali, true, new DateOnly(2026, 12, 1));
        account.IsFamily.Should().BeTrue();
        account.Outstanding.Should().Be(3500 + 2700);

        await w.PayAsync(ali, 6200, new DateOnly(2026, 12, 1), family: true);
        (await w.BalanceAsync(ali)).Should().Be(0);
        (await w.BalanceAsync(sara)).Should().Be(0);
    }

    [Fact]
    public async Task One_off_charges_refresh_unpaid_vouchers_only()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        await w.GenerateAsync(Dec);
        var vouchers = Services.Vouchers(w.F);
        var chargeId = await vouchers.AddChargeAsync(new ChargeModel { StudentId = ali, Description = "Lost library book", Amount = 450, Month = Dec });
        (await w.VoucherAsync(ali, Dec)).Lines.Should().Contain(l => l.Kind == VoucherLineKind.Charge && l.Net == 450);
        (await w.BalanceAsync(ali)).Should().Be(3450);

        await vouchers.DeleteChargeAsync(chargeId);
        (await w.BalanceAsync(ali)).Should().Be(3000);

        await w.PayAsync(ali, 100, new DateOnly(2026, 12, 1));
        await FluentActions.Awaiting(() => vouchers.AddChargeAsync(new ChargeModel { StudentId = ali, Description = "Trip", Amount = 800, Month = Dec }))
            .Should().ThrowAsync<BusinessRuleException>();
        var jan = await vouchers.AddChargeAsync(new ChargeModel { StudentId = ali, Description = "Trip", Amount = 800, Month = new DateOnly(2027, 1, 1) });
        await w.GenerateAsync(new DateOnly(2027, 1, 1));
        (await w.VoucherAsync(ali, new DateOnly(2027, 1, 1))).Lines.Should().Contain(l => l.ChargeId == jan);
    }

    [Fact]
    public async Task Cancelled_vouchers_can_be_generated_again()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        await w.GenerateAsync(Dec);
        var v = await w.VoucherAsync(ali, Dec);
        await Services.Vouchers(w.F).CancelAsync(v.Id);
        (await w.BalanceAsync(ali)).Should().Be(0);
        (await w.GenerateAsync(Dec)).Created.Should().Be(1);
        (await w.BalanceAsync(ali)).Should().Be(3000);
    }

    [Fact]
    public async Task Reports_defaulters_ledger_summary_and_collection()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        var bilal = await w.AdmitAsync("Bilal", "0300-1000002", w.C2A);
        await w.GenerateAsync(Nov);
        await w.GenerateAsync(Dec);
        await w.PayAsync(bilal, 3500, new DateOnly(2026, 11, 9));
        var reversed = await w.PayAsync(bilal, 3500, new DateOnly(2026, 12, 9));
        await Services.Collection(w.F).ReverseAsync(reversed, "Entered twice");

        var reports = Services.FeeReports(w.F);
        var defaulters = await reports.DefaultersAsync(new DefaulterFilter());
        defaulters.Should().HaveCount(2);
        var a = defaulters.Single(d => d.StudentId == ali);
        a.MonthsOverdue.Should().Be(2);
        a.Outstanding.Should().Be(6000);
        a.GuardianMobile.Should().Be("03001000001");
        defaulters.Single(d => d.StudentId == bilal).MonthsOverdue.Should().Be(1);
        (await reports.DefaultersAsync(new DefaulterFilter(MinMonths: 2))).Should().ContainSingle(d => d.StudentId == ali);
        (await reports.DefaultersAsync(new DefaulterFilter(ClassId: w.C2))).Should().ContainSingle(d => d.StudentId == bilal);
        (await reports.DefaultersExcelAsync(new DefaulterFilter())).Should().NotBeEmpty();

        var ledger = await reports.LedgerAsync(bilal);
        ledger.Last().Balance.Should().Be(await w.BalanceAsync(bilal));
        ledger.Should().Contain(e => e.Description.StartsWith("Reversal"));

        var summary = await reports.MonthlySummaryAsync(Nov);
        summary.Sum(s => s.Billed).Should().Be(6500);
        summary.Sum(s => s.Collected).Should().Be(3500);
        summary.Sum(s => s.Outstanding).Should().Be(3000);

        var collection = await reports.CollectionAsync(new CollectionFilter(new(2026, 11, 1), new(2026, 12, 31)));
        collection.Total.Should().Be(3500);
        collection.Reversed.Should().Be(3500);
        collection.Rows.Should().HaveCount(2);
    }

    [Fact]
    public async Task Withdrawal_sees_outstanding_fees()
    {
        var w = await NewWorldAsync();
        var ali = await w.AdmitAsync("Ali", "0300-1000001", w.C1A);
        await w.GenerateAsync(Dec);
        var withdrawals = new WithdrawalService(w.F, w.F.User, new Infrastructure.Services.SequenceGenerator(w.F.CurrentSchool), Services.Balance(w.F), new WithdrawalValidator());
        (await withdrawals.OutstandingAsync(ali)).Should().Be(3000);
        await FluentActions.Awaiting(() => withdrawals.WithdrawAsync(new WithdrawalModel { StudentId = ali })).Should().ThrowAsync<BusinessRuleException>();
    }
}
