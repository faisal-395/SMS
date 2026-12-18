using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Common;
using SchoolMS.Application.Attendance;
using SchoolMS.Application.Exams;
using SchoolMS.Application.Fees;
using SchoolMS.Application.Students;
using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Fees;
using SchoolMS.Domain.Students;
using SchoolMS.Tests.TestSupport;

namespace SchoolMS.Tests.Flows;

/// <summary>
/// Phase 9: one school year end to end. Session 2026-27 runs April to March with monthly vouchers,
/// on-time, late and defaulting payers, attendance every month, two weighted exam terms, then
/// promotion into 2027-28 and the first voucher of the new session (arrears carried, new class fee).
/// The clock moves through the year so every "not in the future" rule is exercised for real.
/// </summary>
public class FullYearFlowTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private const decimal Tuition1 = 3000, Tuition2 = 3500, Tuition2Next = 3850, ExamFee = 1000, AdmissionFee = 5000, Fine = 200;

    [Fact]
    public async Task A_full_school_year_from_admission_to_promotion()
    {
        var clock = new FixedClock(At(new DateOnly(2026, 4, 1)));
        var f = database.CreateFactory(await database.CreateSchoolAsync("Iqra Public School"), clock: clock);

        // ---------------------------------------------------------------- setup
        Guid session, next, class1, class2, c1a, c2a, english, maths, tuitionHead;
        await using (var db = f.CreateDb())
        {
            var s1 = new AcademicSession { Name = "2026-27", StartDate = new(2026, 4, 1), EndDate = new(2027, 3, 31), IsActive = true };
            var s2 = new AcademicSession { Name = "2027-28", StartDate = new(2027, 4, 1), EndDate = new(2028, 3, 31) };
            var k1 = new SchoolClass { Name = "Class 1", DisplayOrder = 1 };
            var k2 = new SchoolClass { Name = "Class 2", DisplayOrder = 2 };
            Section a1 = new() { Name = "A" }, a2 = new() { Name = "A" };
            k1.Sections.Add(a1); k2.Sections.Add(a2);
            var en = new Subject { Name = "English" };
            var ma = new Subject { Name = "Maths" };
            var tuition = new FeeHead { Name = "Tuition Fee", Frequency = FeeFrequency.Monthly, DisplayOrder = 1 };
            var admission = new FeeHead { Name = "Admission Fee", Frequency = FeeFrequency.OneTime, DisplayOrder = 2 };
            var exam = new FeeHead { Name = "Exam Fee", Frequency = FeeFrequency.CustomMonths, Months = "10,3", DisplayOrder = 3 };
            db.AcademicSessions.AddRange(s1, s2);
            db.Classes.AddRange(k1, k2);
            db.Subjects.AddRange(en, ma);
            db.ClassSubjects.AddRange(
                new ClassSubject { Class = k1, Subject = en }, new ClassSubject { Class = k1, Subject = ma },
                new ClassSubject { Class = k2, Subject = en }, new ClassSubject { Class = k2, Subject = ma });
            db.FeeHeads.AddRange(tuition, admission, exam);
            db.FeeStructures.AddRange(
                new FeeStructure { Session = s1, Class = k1, FeeHead = tuition, Amount = Tuition1 },
                new FeeStructure { Session = s1, Class = k1, FeeHead = admission, Amount = AdmissionFee },
                new FeeStructure { Session = s1, Class = k1, FeeHead = exam, Amount = ExamFee },
                new FeeStructure { Session = s1, Class = k2, FeeHead = tuition, Amount = Tuition2 },
                new FeeStructure { Session = s1, Class = k2, FeeHead = exam, Amount = ExamFee },
                new FeeStructure { Session = s2, Class = k1, FeeHead = tuition, Amount = Tuition1 },
                new FeeStructure { Session = s2, Class = k2, FeeHead = tuition, Amount = Tuition2Next });
            db.FeeSettings.Add(new FeeSettings { DueDay = 10, LateFineKind = LateFineKind.Fixed, LateFineAmount = Fine });
            await db.SaveChangesAsync();
            (session, next, class1, class2, c1a, c2a, english, maths, tuitionHead) = (s1.Id, s2.Id, k1.Id, k2.Id, a1.Id, a2.Id, en.Id, ma.Id, tuition.Id);
        }

        var mobile = 1000000;
        async Task<Guid> Admit(string name, Guid section, DateOnly admitted) =>
            await Services.Students(f).AdmitAsync(new AdmissionModel
            {
                SessionId = session, SectionId = section,
                Student = new StudentEditModel { FullName = name, FatherName = "Muhammad Aslam", Gender = Gender.Male, AdmissionDate = admitted },
                Guardian = new GuardianModel { Name = "Muhammad Aslam", Relation = "Father", Mobile = $"0300-{mobile++}" },
            });

        // Class 1: Ahmed and Bilal pay on time, Danish pays late, Faisal never pays, Hamza fails the year.
        var ahmed = await Admit("Ahmed Raza", c1a, new(2026, 4, 1));
        var bilal = await Admit("Bilal Hussain", c1a, new(2026, 4, 1));
        var danish = await Admit("Danish Ali", c1a, new(2026, 4, 1));
        var faisal = await Admit("Faisal Khan", c1a, new(2026, 4, 1));
        var hamza = await Admit("Hamza Iqbal", c1a, new(2026, 4, 1));
        // Class 2 is the top class here, so its students graduate.
        var zainab = await Admit("Zainab Fatima", c2a, new(2025, 4, 1));
        string[] class1Names = ["Ahmed Raza", "Bilal Hussain", "Danish Ali", "Faisal Khan", "Hamza Iqbal"];
        Guid[] class1Ids = [ahmed, bilal, danish, faisal, hamza];

        // ---------------------------------------------------------------- 12 months of fees and attendance
        var months = Enumerable.Range(0, 12).Select(i => new DateOnly(2026, 4, 1).AddMonths(i)).ToList();
        decimal collected = 0, fines = 0;
        foreach (var month in months)
        {
            clock.UtcNow = At(month);
            var gen = await Services.Vouchers(f).GenerateAsync(new GenerateRequest(session, month));
            gen.Created.Should().Be(6, $"every student gets a voucher for {month:MMM yyyy}");

            // On-time payers settle on the 5th.
            clock.UtcNow = At(month.AddDays(4));
            foreach (var s in new[] { ahmed, bilal, hamza, zainab })
                collected += await PayAllAsync(s, month.AddDays(4));

            // Attendance on the first weekday after the 5th: Bilal is absent once a month, Hamza late.
            var day = month.AddDays(5);
            while (day.DayOfWeek is DayOfWeek.Sunday or DayOfWeek.Saturday) day = day.AddDays(1);
            clock.UtcNow = At(day);
            var sheet = await Services.Attendance(f).GetSheetAsync(c1a, day);
            await Services.Attendance(f).SaveAsync(new SaveAttendanceRequest(c1a, day, sheet.Rows.Select(r => new AttendanceEntry(r.StudentId,
                r.StudentId == bilal ? AttendanceStatus.Absent : r.StudentId == hamza ? AttendanceStatus.Late : AttendanceStatus.Present)).ToList()));

            // Danish pays on the 20th, after the due date, so a fine is added.
            clock.UtcNow = At(month.AddDays(19));
            var before = await Services.Collection(f).GetAccountAsync(danish, false, month.AddDays(19));
            before.FineTotal.Should().Be(Fine);
            fines += before.FineTotal;
            collected += await PayAllAsync(danish, month.AddDays(19));
        }

        async Task<decimal> PayAllAsync(Guid student, DateOnly date)
        {
            var account = await Services.Collection(f).GetAccountAsync(student, false, date);
            if (account.Payable == 0) return 0;
            await Services.Collection(f).CollectAsync(new PaymentRequest { StudentId = student, Amount = account.Payable, Date = date });
            return account.Payable;
        }

        // Billing: 12 × tuition, admission once (new Class 1 students), exam fee in October and March.
        var class1Year = 12 * Tuition1 + AdmissionFee + 2 * ExamFee;
        var class2Year = 12 * Tuition2 + 2 * ExamFee;
        (await Services.Balance(f).GetOutstandingAsync(faisal)).Should().Be(class1Year, "Faisal has paid nothing all year");
        foreach (var paid in new[] { ahmed, bilal, danish, hamza, zainab })
            (await Services.Balance(f).GetOutstandingAsync(paid)).Should().Be(0);
        collected.Should().Be(4 * class1Year + class2Year + fines);
        fines.Should().Be(12 * Fine);

        await using (var db = f.CreateDb())
        {
            (await db.FeeVouchers.CountAsync()).Should().Be(72);
            (await db.FeeVouchers.CountAsync(v => v.StudentId == faisal && v.Status == VoucherStatus.Unpaid)).Should().Be(12);
            (await db.Payments.SumAsync(p => p.Amount)).Should().Be(collected);
        }

        // Reports agree with the ledger.
        var collection = await Services.FeeReports(f).CollectionAsync(new CollectionFilter(new(2026, 4, 1), new(2027, 3, 31)));
        collection.Total.Should().Be(collected);
        var defaulters = await Services.FeeReports(f).DefaultersAsync(new DefaulterFilter());
        defaulters.Should().ContainSingle().Which.Should().Match<DefaulterRow>(d => d.StudentId == faisal && d.Outstanding == class1Year && d.MonthsOverdue >= 11);
        var march = await Services.FeeReports(f).MonthlySummaryAsync(new DateOnly(2027, 3, 1));
        march.Single(r => r.ClassId == class1).Billed.Should().Be(5 * (Tuition1 + ExamFee) + Fine, "Danish's late fine is billed on his March voucher");
        march.Single(r => r.ClassId == class2).Outstanding.Should().Be(0);
        var ledger = await Services.FeeReports(f).LedgerAsync(danish);
        ledger[^1].Balance.Should().Be(0);
        ledger.Sum(l => l.Debit).Should().Be(class1Year + 12 * Fine);

        // Attendance over the year: 12 marked days, Bilal absent each time, late counts as present.
        var percent = await Services.AttendanceReports(f).PercentagesAsync(new PercentFilter(new(2026, 4, 1), new(2027, 3, 31), SectionId: c1a));
        percent.Should().HaveCount(5);
        percent.Single(p => p.StudentId == bilal).Counts.Should().Be(new AttendanceCounts(0, 12, 0, 0));
        percent.Single(p => p.StudentId == hamza).Counts.Percent.Should().Be(100m);
        percent.Single(p => p.StudentId == ahmed).Counts.Percent.Should().Be(100m);

        // ---------------------------------------------------------------- exams
        clock.UtcNow = At(new DateOnly(2027, 3, 25));
        async Task<Guid> Term(string name, decimal weight)
        {
            var id = await Services.ExamSetup(f).SaveTermAsync(new ExamTermModel { SessionId = session, Name = name, Weightage = weight });
            foreach (var cls in new[] { class1, class2 })
                await Services.ExamSetup(f).SavePapersAsync(id, cls,
                [
                    new PaperInput { SubjectId = english, SubjectName = "English", Included = true, TotalMarks = 100, PassingMarks = 40 },
                    new PaperInput { SubjectId = maths, SubjectName = "Maths", Included = true, TotalMarks = 100, PassingMarks = 40 },
                ]);
            return id;
        }
        async Task Mark(Guid term, Guid section, Guid subject, params (Guid Student, decimal Marks)[] marks)
        {
            var sheet = await Services.Marks(f).SheetAsync(term, section, subject);
            await Services.Marks(f).SaveAsync(new SaveMarksRequest(sheet.PaperId, section, marks.Select(m => new MarkEntry(m.Student, m.Marks, false)).ToList()));
        }

        var mid = await Term("Mid Term", 40);
        var final = await Term("Final Term", 60);
        foreach (var term in new[] { mid, final })
        {
            await Mark(term, c1a, english, (ahmed, 92), (bilal, 75), (danish, 64), (faisal, 58), (hamza, 30));
            await Mark(term, c1a, maths, (ahmed, 88), (bilal, 81), (danish, 70), (faisal, 49), (hamza, 35));
            await Mark(term, c2a, english, (zainab, 85));
            await Mark(term, c2a, maths, (zainab, 90));
        }
        await Services.ExamSetup(f).SetPublishedAsync(final, true);

        var annual = await Services.Results(f).SectionAsync(null, session, c1a);
        annual.Students.Single(s => s.StudentId == ahmed).SectionPosition.Should().Be(1);
        annual.Students.Single(s => s.StudentId == ahmed).Percent.Should().Be(90m);
        annual.Students.Single(s => s.StudentId == hamza).Status.Should().Be(ResultStatus.Fail);
        annual.Students.Where(s => s.Status == ResultStatus.Pass).Should().HaveCount(4);
        (await Services.Results(f).ResultCardsPdfAsync(null, session, c1a)).Should().NotBeEmpty();

        // ---------------------------------------------------------------- promotion into 2027-28
        var plan1 = await Services.PromotionWithResults(f).PlanAsync(session, c1a, next);
        plan1.SuggestedTargetClassId.Should().Be(class2);
        plan1.Candidates.Single(c => c.StudentId == hamza).Decision.Should().Be(PromotionDecision.Detain);
        var r1 = await Services.PromotionWithResults(f).PromoteAsync(new PromotionRequest(session, c1a, next, c2a,
            plan1.Candidates.Select(c => (c.StudentId, c.Decision)).ToList()));
        r1.Should().Be(new PromotionResult(4, 1, 0, 0));

        var plan2 = await Services.PromotionWithResults(f).PlanAsync(session, c2a, next);
        plan2.IsFinalClass.Should().BeTrue();
        var r2 = await Services.PromotionWithResults(f).PromoteAsync(new PromotionRequest(session, c2a, next, null,
            plan2.Candidates.Select(c => (c.StudentId, c.Decision)).ToList()));
        r2.Should().Be(new PromotionResult(0, 0, 1, 0));

        // Running promotion again is harmless.
        (await Services.PromotionWithResults(f).PromoteAsync(new PromotionRequest(session, c1a, next, c2a,
            plan1.Candidates.Select(c => (c.StudentId, PromotionDecision.Promote)).ToList()))).Skipped.Should().Be(5);

        // ---------------------------------------------------------------- the new session
        clock.UtcNow = At(new DateOnly(2027, 4, 1));
        await Services.Sessions(f).SetActiveAsync(next);
        var april = new DateOnly(2027, 4, 1);
        (await Services.Vouchers(f).GenerateAsync(new GenerateRequest(next, april))).Created.Should().Be(5, "Zainab graduated");

        await using (var db = f.CreateDb())
        {
            var vouchers = await db.FeeVouchers.AsNoTracking().Include(v => v.Lines).Where(v => v.Month == april).ToDictionaryAsync(v => v.StudentId);
            vouchers.Should().NotContainKey(zainab);
            vouchers[ahmed].Lines.Should().ContainSingle(l => l.FeeHeadId == tuitionHead).Which.Net.Should().Be(Tuition2Next, "promoted to Class 2");
            vouchers[ahmed].Lines.Should().NotContain(l => l.Kind == VoucherLineKind.Fee && l.Net == AdmissionFee, "admission is billed once");
            vouchers[hamza].Lines.Single(l => l.FeeHeadId == tuitionHead).Net.Should().Be(Tuition1, "detained in Class 1");
            vouchers[faisal].Arrears.Should().Be(class1Year, "last year's dues carry into the new session");
            vouchers[ahmed].Arrears.Should().Be(0);

            (await db.Students.SingleAsync(s => s.Id == zainab)).Status.Should().Be(StudentStatus.Graduated);
            (await db.Enrollments.CountAsync(e => e.SessionId == next && e.SectionId == c2a)).Should().Be(4);
        }
        (await Services.Balance(f).GetOutstandingAsync(faisal)).Should().Be(class1Year + Tuition2Next);

        // The student list in the new session shows the promoted classes.
        var list = await Services.Students(f).SearchAsync(new StudentFilter(SectionId: c2a), new PageRequest(PageSize: 50));
        list.Items.Select(i => i.FullName).Should().BeEquivalentTo(class1Names.Where(n => n != "Hamza Iqbal"));
        class1Ids.Should().HaveCount(5);
    }

    private static DateTime At(DateOnly date) => date.ToDateTime(new TimeOnly(5, 0), DateTimeKind.Utc);
}
