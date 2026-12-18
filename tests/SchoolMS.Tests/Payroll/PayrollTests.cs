using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Common;
using SchoolMS.Application.Payroll;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Payroll;
using SchoolMS.Domain.Staffing;
using SchoolMS.Tests.TestSupport;

namespace SchoolMS.Tests.Payroll;

public class PayrollTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly DateOnly Nov = new(2026, 11, 1);

    private async Task<(TestFactory F, Guid Sana, Guid Bilal, Guid Newbie)> NewSchoolAsync()
    {
        var f = database.CreateFactory(await database.CreateSchoolAsync(), clock: new FixedClock(new DateTime(2026, 12, 10, 5, 0, 0, DateTimeKind.Utc)));
        f.User.Roles.Add(Roles.Admin);
        await using var db = f.CreateDb();
        var sana = new Staff { EmployeeNo = "EMP-001", FullName = "Sana Iqbal", Designation = "Teacher", JoinDate = new(2020, 3, 1), BasicSalary = 30_000 };
        var bilal = new Staff { EmployeeNo = "EMP-002", FullName = "Bilal Ahmed", Designation = "Clerk", JoinDate = new(2022, 8, 1), BasicSalary = 24_000, IsTeacher = false };
        var newbie = new Staff { EmployeeNo = "EMP-003", FullName = "Hina Raza", Designation = "Teacher", JoinDate = new(2026, 11, 16), BasicSalary = 30_000 };
        var gone = new Staff { EmployeeNo = "EMP-004", FullName = "Old Staff", JoinDate = new(2019, 1, 1), BasicSalary = 20_000, Status = StaffStatus.Resigned };
        db.Staff.AddRange(sana, bilal, newbie, gone);
        await db.SaveChangesAsync();
        return (f, sana.Id, bilal.Id, newbie.Id);
    }

    private static async Task ComponentsAsync(TestFactory f, Guid bilal)
    {
        var setup = Services.PayrollSetup(f);
        await setup.SaveComponentAsync(new SalaryComponentModel { Name = "House rent", Kind = SalaryComponentKind.Allowance, CalcType = SalaryCalcType.PercentOfBasic, Amount = 40 });
        await setup.SaveComponentAsync(new SalaryComponentModel { Name = "Conveyance", Kind = SalaryComponentKind.Allowance, Amount = 2000 });
        await setup.SaveComponentAsync(new SalaryComponentModel { Name = "EOBI", Kind = SalaryComponentKind.Deduction, Amount = 370 });
        // Bilal gets a bigger conveyance allowance.
        await setup.SaveComponentAsync(new SalaryComponentModel { Name = "Conveyance", Kind = SalaryComponentKind.Allowance, Amount = 3500, StaffId = bilal });
    }

    [Fact]
    public async Task Generating_creates_draft_slips_for_staff_on_roll()
    {
        var (f, sana, bilal, newbie) = await NewSchoolAsync();
        await ComponentsAsync(f, bilal);
        // Sana: 3 absences in November (1 free) → 2 unpaid days; a holiday absence is ignored.
        await using (var db = f.CreateDb())
        {
            db.Holidays.Add(new Holiday { Title = "Iqbal Day", FromDate = new(2026, 11, 9), ToDate = new(2026, 11, 9) });
            foreach (var d in new[] { 3, 4, 5, 9 }) db.StaffAttendance.Add(new StaffAttendance { StaffId = sana, Date = new(2026, 11, d), Status = AttendanceStatus.Absent });
            await db.SaveChangesAsync();
        }

        var result = await Services.Payroll(f).GenerateAsync(Nov);
        result.Should().Be(new GenerateResult(3, 0, 0, 0));
        var month = await Services.Payroll(f).MonthAsync(Nov);
        month.StaffWithoutSlip.Should().Be(0);
        month.Slips.Select(s => s.SlipNo).Should().Equal("SAL-2611-001", "SAL-2611-002", "SAL-2611-003");

        var s = month.Slips.Single(x => x.StaffId == sana);
        (s.PayableBasic, s.Allowances, s.Deductions, s.DaysAbsent, s.UnpaidDays).Should().Be((30_000m, 14_000m, 370m + 2000m, 3, 2m));
        s.NetSalary.Should().Be(30_000 + 14_000 - 2370);
        s.Status.Should().Be(SalarySlipStatus.Draft);

        month.Slips.Single(x => x.StaffId == bilal).Allowances.Should().Be(9600 + 3500, "the personal conveyance replaces the school-wide one");
        var h = month.Slips.Single(x => x.StaffId == newbie);
        (h.PayableBasic, h.Allowances).Should().Be((15_000m, 6000m + 2000m), "joined on the 16th of a 30-day month");
    }

    [Fact]
    public async Task Edits_survive_regeneration_and_finalized_slips_are_locked()
    {
        var (f, sana, bilal, _) = await NewSchoolAsync();
        await ComponentsAsync(f, bilal);
        var payroll = Services.Payroll(f);
        await payroll.GenerateAsync(Nov);
        var id = (await payroll.MonthAsync(Nov)).Slips.Single(x => x.StaffId == sana).Id;

        var slip = await payroll.GetSlipAsync(id);
        slip.Lines.RemoveAll(l => l.Name == "EOBI");
        slip.Lines.Add(new SlipLineModel { Name = "Eid bonus", Kind = SalaryComponentKind.Allowance, Amount = 5000 });
        slip.Lines.Add(new SlipLineModel { Name = "Advance recovery", Kind = SalaryComponentKind.Deduction, Amount = 3000 });
        slip.Remarks = "Advance of Rs 9,000 in three parts";
        await payroll.SaveSlipAsync(slip);

        // A component changes; regeneration recomputes automatic lines but keeps the edits.
        await using (var db = f.CreateDb())
        {
            (await db.SalaryComponents.SingleAsync(c => c.Name == "House rent")).Amount = 50;
            await db.SaveChangesAsync();
        }
        (await payroll.GenerateAsync(Nov)).Updated.Should().Be(3);
        slip = await payroll.GetSlipAsync(id);
        slip.Lines.Where(l => l.Amount > 0).Select(l => (l.Name, l.Amount)).Should().BeEquivalentTo(
            [("House rent", 15_000m), ("Conveyance", 2000m), ("Eid bonus", 5000m), ("Advance recovery", 3000m)]);
        slip.Net.Should().Be(30_000 + 22_000 - 3000);
        slip.Remarks.Should().Be("Advance of Rs 9,000 in three parts");

        (await payroll.FinalizeAsync([id])).Should().Be(1);
        await FluentActions.Awaiting(() => payroll.SaveSlipAsync(slip)).Should().ThrowAsync<BusinessRuleException>().WithMessage("Only draft*");
        (await payroll.GenerateAsync(Nov)).Locked.Should().Be(1);
        await FluentActions.Awaiting(() => Services.StaffAttendance(f).SaveAsync(new(2026, 11, 20), [new(sana, AttendanceStatus.Absent)]))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*finalized*");

        // Paying needs finalized slips; reopening needs admin or principal.
        var bilalSlip = (await payroll.MonthAsync(Nov)).Slips.Single(x => x.StaffId == bilal).Id;
        await FluentActions.Awaiting(() => payroll.MarkPaidAsync(new([id, bilalSlip], new(2026, 12, 1), "Cash", null)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("Finalize*");
        f.User.Roles.Clear();
        f.User.Roles.Add(Roles.Accountant);
        await FluentActions.Awaiting(() => payroll.ReopenAsync([id])).Should().ThrowAsync<ForbiddenException>();
        (await payroll.MarkPaidAsync(new([id], new(2026, 12, 1), "Bank transfer", "TRX-88"))).Should().Be(1);
        var row = (await payroll.MonthAsync(Nov)).Slips.Single(x => x.Id == id);
        (row.Status, row.PaidOn, row.PaymentMethod).Should().Be((SalarySlipStatus.Paid, new DateOnly(2026, 12, 1), "Bank transfer"));
        (await payroll.DeleteDraftsAsync([id])).Should().Be(0);
    }

    [Fact]
    public async Task Reopened_slips_can_be_corrected()
    {
        var (f, sana, _, _) = await NewSchoolAsync();
        var payroll = Services.Payroll(f);
        await payroll.GenerateAsync(Nov);
        var id = (await payroll.MonthAsync(Nov)).Slips.Single(x => x.StaffId == sana).Id;
        await payroll.FinalizeAsync([id]);
        (await payroll.ReopenAsync([id])).Should().Be(1);
        await Services.StaffAttendance(f).SaveAsync(new(2026, 11, 20), [new(sana, AttendanceStatus.Absent)]);
        await Services.StaffAttendance(f).SaveAsync(new(2026, 11, 23), [new(sana, AttendanceStatus.Absent)]);
        await payroll.GenerateAsync(Nov);
        (await payroll.GetSlipAsync(id)).UnpaidDays.Should().Be(1);
    }

    [Fact]
    public async Task Staff_attendance_sheet_and_register()
    {
        var (f, sana, bilal, newbie) = await NewSchoolAsync();
        var att = Services.StaffAttendance(f);
        var sheet = await att.SheetAsync(new(2026, 12, 1));
        sheet.Rows.Select(r => r.Name).Should().Equal("Sana Iqbal", "Bilal Ahmed", "Hina Raza");
        sheet.Rows.Should().OnlyContain(r => r.Status == AttendanceStatus.Present && !r.IsSaved);

        var counts = await att.SaveAsync(new(2026, 12, 1), [new(sana, AttendanceStatus.Late, "Traffic"), new(bilal, AttendanceStatus.Absent), new(newbie, AttendanceStatus.Present)]);
        (counts.Present, counts.Absent, counts.Late).Should().Be((1, 1, 1));
        sheet = await att.SheetAsync(new(2026, 12, 1));
        sheet.AlreadyMarked.Should().BeTrue();
        sheet.Rows.Single(r => r.StaffId == sana).Remarks.Should().Be("Traffic");

        await FluentActions.Awaiting(() => att.SaveAsync(new(2026, 12, 11), [new(sana, AttendanceStatus.Present)]))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*future*");

        var reg = await att.RegisterAsync(new(2026, 12, 15));
        reg.Days.Should().HaveCount(31);
        reg.Rows.Single(r => r.StaffId == bilal).Counts.Absent.Should().Be(1);
        reg.Rows.Single(r => r.StaffId == sana).Cells[0].Should().Be(AttendanceStatus.Late);
    }

    [Fact]
    public async Task Components_are_validated_and_slips_print()
    {
        var (f, _, bilal, _) = await NewSchoolAsync();
        var setup = Services.PayrollSetup(f);
        await FluentActions.Awaiting(() => setup.SaveComponentAsync(new SalaryComponentModel { Name = "House rent", CalcType = SalaryCalcType.PercentOfBasic, Amount = 140 }))
            .Should().ThrowAsync<FluentValidation.ValidationException>();
        await FluentActions.Awaiting(() => setup.SaveComponentAsync(new SalaryComponentModel { Name = "Absence deduction", Amount = 10 }))
            .Should().ThrowAsync<FluentValidation.ValidationException>();
        await ComponentsAsync(f, bilal);
        await FluentActions.Awaiting(() => setup.SaveComponentAsync(new SalaryComponentModel { Name = "eobi", Kind = SalaryComponentKind.Deduction, Amount = 10 }))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*already exists*");
        (await setup.ComponentsAsync()).Should().HaveCount(4);

        await setup.SaveSettingsAsync(new PayrollSettingsModel { DeductAbsences = false, FreeAbsencesPerMonth = 0, LatesPerAbsence = 0 });
        (await setup.GetSettingsAsync()).DeductAbsences.Should().BeFalse();

        var payroll = Services.Payroll(f);
        await payroll.GenerateAsync(Nov);
        (await payroll.SlipsPdfAsync(null, Nov)).Should().NotBeEmpty();
        (await payroll.SheetPdfAsync(Nov)).Should().NotBeEmpty();
        (await payroll.SheetExcelAsync(Nov)).Should().NotBeEmpty();
        await FluentActions.Awaiting(() => payroll.SheetPdfAsync(new(2026, 10, 1))).Should().ThrowAsync<BusinessRuleException>();
        await FluentActions.Awaiting(() => payroll.GenerateAsync(new(2027, 3, 1))).Should().ThrowAsync<BusinessRuleException>();
    }
}
