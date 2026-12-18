using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Attendance;
using SchoolMS.Application.Common;
using SchoolMS.Application.Dashboard;
using SchoolMS.Application.Fees;
using SchoolMS.Application.Security;
using SchoolMS.Application.Students;
using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Exams;
using SchoolMS.Domain.Fees;
using SchoolMS.Domain.Staffing;
using SchoolMS.Domain.Students;
using SchoolMS.Tests.TestSupport;

namespace SchoolMS.Tests.Dashboard;

public class DashboardTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly DateOnly Today = new(2026, 12, 18), Nov = new(2026, 11, 1), Dec = new(2026, 12, 1);

    /// <summary>
    /// Class 1 A (tuition 3000): Sara, Zara (girls). Class 2 A (tuition 3500): Ali (boy). Vouchers for Nov and Dec, due on the 10th.
    /// Ali paid Nov (20 Nov) and Dec (today); Sara paid 1000 on 5 Dec. Today Class 1 A is marked: Sara present, Zara absent.
    /// Teacher Nadia teaches English in Class 1 A and is class teacher of Class 2 A.
    /// </summary>
    private sealed record World(TestFactory F, Guid Session, Guid C1A, Guid C2A, Guid Ali, Guid Sara, Guid Zara, Guid Nadia, Guid English, Guid Term);

    private async Task<World> NewWorldAsync()
    {
        var f = database.CreateFactory(await database.CreateSchoolAsync(), clock: new FixedClock(new DateTime(2026, 12, 18, 5, 0, 0, DateTimeKind.Utc)));
        f.User.Roles.Add(Roles.Admin);
        var session = new AcademicSession { Name = "2026-27", StartDate = new(2026, 4, 1), EndDate = new(2027, 3, 31), IsActive = true };
        var c1 = new SchoolClass { Name = "Class 1", DisplayOrder = 1 };
        var c2 = new SchoolClass { Name = "Class 2", DisplayOrder = 2 };
        Section a1 = new() { Name = "A" }, a2 = new() { Name = "A" };
        c1.Sections.Add(a1); c2.Sections.Add(a2);
        var tuition = new FeeHead { Name = "Tuition Fee", Frequency = FeeFrequency.Monthly, DisplayOrder = 1 };
        var english = new Subject { Name = "English" };
        var nadia = new Staff { EmployeeNo = "EMP-001", FullName = "Nadia Khan", Designation = "Teacher", IsTeacher = true, JoinDate = new(2020, 1, 1), BasicSalary = 30_000 };
        await using (var db = f.CreateDb())
        {
            db.AcademicSessions.Add(session);
            db.Classes.AddRange(c1, c2);
            db.FeeHeads.Add(tuition);
            db.Subjects.Add(english);
            db.Staff.Add(nadia);
            db.FeeStructures.AddRange(
                new FeeStructure { Session = session, Class = c1, FeeHead = tuition, Amount = 3000 },
                new FeeStructure { Session = session, Class = c2, FeeHead = tuition, Amount = 3500 });
            db.FeeSettings.Add(new FeeSettings { DueDay = 10, LateFineKind = LateFineKind.None });
            await db.SaveChangesAsync();
            a2.ClassTeacherId = nadia.Id;
            db.TeacherAssignments.Add(new TeacherAssignment { SessionId = session.Id, SectionId = a1.Id, SubjectId = english.Id, StaffId = nadia.Id });
            await db.SaveChangesAsync();
        }

        async Task<Guid> Admit(string name, Gender gender, Guid section, string mobile) =>
            await Services.Students(f).AdmitAsync(new AdmissionModel
            {
                SessionId = session.Id, SectionId = section,
                Student = new StudentEditModel { FullName = name, FatherName = "Tariq", Gender = gender, AdmissionDate = new(2025, 1, 1) },
                Guardian = new GuardianModel { Name = "Tariq", Relation = "Father", Mobile = mobile },
            });
        var ali = await Admit("Ali Raza", Gender.Male, a2.Id, "0300-1000001");
        var sara = await Admit("Sara Ahmed", Gender.Female, a1.Id, "0300-1000002");
        var zara = await Admit("Zara Bibi", Gender.Female, a1.Id, "0300-1000003");

        await Services.Vouchers(f).GenerateAsync(new GenerateRequest(session.Id, Nov));
        await Services.Vouchers(f).GenerateAsync(new GenerateRequest(session.Id, Dec));
        var collect = Services.Collection(f);
        await collect.CollectAsync(new PaymentRequest { StudentId = ali, Amount = 3500, Date = new(2026, 11, 20) });
        await collect.CollectAsync(new PaymentRequest { StudentId = ali, Amount = 3500, Date = Today });
        await collect.CollectAsync(new PaymentRequest { StudentId = sara, Amount = 1000, Date = new(2026, 12, 5) });

        var term = new ExamTerm { SessionId = session.Id, Name = "Mid Term", Weightage = 50 };
        var paper = new ExamPaper { Term = term, ClassId = c1.Id, SubjectId = english.Id, TotalMarks = 50, PassingMarks = 20, Date = new(2026, 12, 1) };
        await using (var db = f.CreateDb())
        {
            db.ExamTerms.Add(term);
            db.ExamPapers.Add(paper);
            db.Marks.Add(new Mark { Paper = paper, StudentId = sara, Obtained = 40 });
            db.StudentAttendance.AddRange(
                new StudentAttendance { StudentId = sara, SessionId = session.Id, SectionId = a1.Id, Date = Today, Status = AttendanceStatus.Present },
                new StudentAttendance { StudentId = zara, SessionId = session.Id, SectionId = a1.Id, Date = Today, Status = AttendanceStatus.Absent });
            await db.SaveChangesAsync();
        }
        return new World(f, session.Id, a1.Id, a2.Id, ali, sara, zara, nadia.Id, english.Id, term.Id);
    }

    private static void BecomeTeacher(World w)
    {
        w.F.User.Roles.Clear();
        w.F.User.Roles.Add(Roles.Teacher);
        w.F.User.AllPermissions = false;
        w.F.User.Permissions.UnionWith([Permissions.Students.View, Permissions.Attendance.Mark, Permissions.Exams.EnterMarks]);
        w.F.User.StaffId = w.Nadia;
    }

    [Fact]
    public async Task Each_role_gets_its_own_dashboard()
    {
        var f = database.CreateFactory(await database.CreateSchoolAsync());
        var dashboard = Services.Dashboard(f);
        f.User.Roles.Add(Roles.Teacher);
        dashboard.KindForUser().Should().Be(DashboardKind.Teacher);
        f.User.Roles.Add(Roles.Accountant);
        dashboard.KindForUser().Should().Be(DashboardKind.Accountant);
        f.User.Roles.Add(Roles.Principal);
        dashboard.KindForUser().Should().Be(DashboardKind.Admin);
        f.User.Roles.Clear();
        dashboard.KindForUser().Should().Be(DashboardKind.Basic);
    }

    [Fact]
    public async Task Admin_dashboard_sums_students_attendance_and_fees()
    {
        var w = await NewWorldAsync();
        var d = await Services.Dashboard(w.F).AdminAsync();

        d.Students.Should().Be(3);
        d.ByClass.Should().Equal(new ClassStrength("Class 1", 0, 2), new ClassStrength("Class 2", 1, 0));
        d.Attendance.Kind.Should().Be(DayKind.School);
        d.Attendance.Counts.Should().Be(new AttendanceCounts(1, 1, 0, 0));
        (d.Attendance.SectionsMarked, d.Attendance.SectionsTotal).Should().Be((1, 2));

        d.Fees.Should().Be(new FeeOverview(CollectedToday: 3500, ReceiptsToday: 1, CollectedThisMonth: 4500, BilledThisMonth: 9500,
            Outstanding: 2000 + 3000 + 6000, Defaulters: 2));
        d.Fees.RecoveryPercent.Should().Be(47.4m);

        d.Trend.Should().HaveCount(6);
        d.Trend[0].Month.Should().Be(new DateOnly(2026, 7, 1));
        d.Trend[^2].Should().Be(new MonthFee(Nov, 9500, 3500));
        d.Trend[^1].Should().Be(new MonthFee(Dec, 9500, 4500));
        (d.AdmissionsThisMonth, d.WithdrawalsThisMonth).Should().Be((0, 0));
        (d.StaffOnRoll, d.StaffMarked).Should().Be((1, false));
    }

    [Fact]
    public async Task Reversed_payments_are_left_out()
    {
        var w = await NewWorldAsync();
        await using (var db = w.F.CreateDb())
        {
            var p = await db.Payments.SingleAsync(x => x.Date == Today);
            p.IsReversed = true;
            p.ReversalReason = "Cheque bounced";
            await db.SaveChangesAsync();
        }
        var d = await Services.Dashboard(w.F).AccountantAsync();
        (d.Fees.CollectedToday, d.Fees.CollectedThisMonth).Should().Be((0m, 1000m));
        d.RecentPayments.Should().HaveCount(2);
        d.Trend[^1].Collected.Should().Be(1000);
    }

    [Fact]
    public async Task Accountant_dashboard_lists_defaulters_payments_and_daily_collection()
    {
        var w = await NewWorldAsync();
        var d = await Services.Dashboard(w.F).AccountantAsync();

        d.TopDefaulters.Select(x => (x.Name, x.Outstanding)).Should().Equal(("Zara Bibi", 6000m), ("Sara Ahmed", 5000m));
        d.RecentPayments.Select(p => (p.StudentName, p.Amount, p.Date)).Should().Equal(
            ("Ali Raza", 3500m, Today), ("Sara Ahmed", 1000m, new DateOnly(2026, 12, 5)), ("Ali Raza", 3500m, new DateOnly(2026, 11, 20)));
        d.RecentPayments[0].ClassLabel.Should().Be("Class 2 - A");
        d.ThisMonth.Should().HaveCount(18, "one bar per day up to today");
        d.ThisMonth.Where(x => x.Amount > 0).Should().Equal(new DayCollection(new(2026, 12, 5), 1000), new DayCollection(Today, 3500));
    }

    [Fact]
    public async Task Dashboards_need_the_report_permissions()
    {
        var w = await NewWorldAsync();
        BecomeTeacher(w);
        var dashboard = Services.Dashboard(w.F);
        await dashboard.Invoking(x => x.AdminAsync()).Should().ThrowAsync<ForbiddenException>();
        await dashboard.Invoking(x => x.AccountantAsync()).Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Teacher_dashboard_shows_own_sections_and_pending_marks()
    {
        var w = await NewWorldAsync();
        BecomeTeacher(w);
        var d = await Services.Dashboard(w.F).TeacherAsync();

        d.Name.Should().Be("Nadia Khan");
        d.Sections.Should().HaveCount(2);
        var c1 = d.Sections[0];
        (c1.Label, c1.IsClassTeacher, c1.Students, c1.MarkedToday, c1.AbsentToday).Should().Be(("Class 1 - A", false, 2, true, 1));
        c1.Subjects.Should().Equal("English");
        var c2 = d.Sections[1];
        (c2.Label, c2.IsClassTeacher, c2.Students, c2.MarkedToday).Should().Be(("Class 2 - A", true, 1, false));

        d.Pending.Should().ContainSingle().Which.Should().Be(
            new PendingMarks(w.Term, "Mid Term", w.C1A, "Class 1 - A", w.English, "English", Entered: 1, Students: 2));

        // Once every student has marks, nothing is pending.
        await using (var db = w.F.CreateDb())
        {
            var paper = await db.ExamPapers.SingleAsync();
            db.Marks.Add(new Mark { PaperId = paper.Id, StudentId = w.Zara, IsAbsent = true });
            await db.SaveChangesAsync();
        }
        (await Services.Dashboard(w.F).TeacherAsync()).Pending.Should().BeEmpty();
    }

    [Fact]
    public async Task Search_finds_students_vouchers_and_receipts()
    {
        var w = await NewWorldAsync();
        var search = Services.Search(w.F);

        (await search.SearchAsync("a")).Should().BeEmpty("one letter is too short");
        var ali = await search.SearchAsync("ali r");
        ali.Should().ContainSingle(h => h.Kind == SearchKind.Student).Which.Url.Should().Be($"/students/{w.Ali}");

        string voucherNo, receiptNo;
        Guid receiptId;
        await using (var db = w.F.CreateDb())
        {
            voucherNo = await db.FeeVouchers.Where(v => v.StudentId == w.Zara && v.Month == Dec).Select(v => v.VoucherNo).SingleAsync();
            var receipt = await db.Payments.Where(p => p.StudentId == w.Sara).SingleAsync();
            (receiptNo, receiptId) = (receipt.ReceiptNo, receipt.Id);
        }
        var byVoucher = await search.SearchAsync(voucherNo.ToLower());
        byVoucher.Should().Contain(h => h.Kind == SearchKind.Voucher && h.Url == $"/fees/collect?student={w.Zara}");
        var byReceipt = await search.SearchAsync(receiptNo);
        byReceipt.Should().Contain(h => h.Kind == SearchKind.Receipt && h.Url == $"/fees/receipts/{receiptId}.pdf");

        // Name matches come before father's-name matches.
        await using (var db = w.F.CreateDb())
        {
            (await db.Students.SingleAsync(s => s.Id == w.Ali)).FatherName = "Zara Khan";
            await db.SaveChangesAsync();
        }
        (await search.SearchAsync("zara")).Select(h => h.Title).Should().Equal("Zara Bibi", "Ali Raza");
        (await search.SearchAsync("nadia")).Should().ContainSingle(h => h.Kind == SearchKind.Staff);
    }

    [Fact]
    public async Task Teachers_search_only_their_own_students_and_no_fees()
    {
        var w = await NewWorldAsync();
        BecomeTeacher(w);
        // Nadia teaches English in Class 1 A and is class teacher of Class 2 A. Take English away: only Class 2 A (Ali) remains hers.
        await using (var db = w.F.CreateDb())
        {
            db.TeacherAssignments.RemoveRange(await db.TeacherAssignments.ToListAsync());
            await db.SaveChangesAsync();
        }
        var hits = await Services.Search(w.F).SearchAsync("ra");
        hits.Select(h => h.Title).Should().Equal("Ali Raza");

        string voucherNo;
        await using (var db = w.F.CreateDb())
            voucherNo = await db.FeeVouchers.Select(v => v.VoucherNo).FirstAsync();
        (await Services.Search(w.F).SearchAsync(voucherNo)).Should().BeEmpty("teachers cannot view fees");
    }

    [Fact]
    public async Task Every_report_exports_to_excel()
    {
        var w = await NewWorldAsync();
        var attendance = Services.AttendanceReports(w.F);

        static IReadOnlyList<string> Column(byte[] file, int column, string sheet = "")
        {
            using var book = new ClosedXML.Excel.XLWorkbook(new MemoryStream(file));
            var ws = sheet == "" ? book.Worksheet(1) : book.Worksheet(sheet);
            return ws.Column(column).CellsUsed().Select(c => c.GetString()).ToList();
        }

        Column(await Services.FeeReports(w.F).MonthlySummaryExcelAsync(Dec), 1).Should().Contain(["Class 1", "Class 2", "Total"]);
        Column(await attendance.RegisterExcelAsync(w.C1A, Dec), 3).Should().Contain(["Sara Ahmed", "Zara Bibi"]);
        Column(await attendance.PercentagesExcelAsync(new PercentFilter(Dec, Today)), 2).Should().Contain(["Sara Ahmed", "Zara Bibi"]);
        Column(await attendance.DailyExcelAsync(Today), 2).Should().Contain("Zara Bibi").And.NotContain("Sara Ahmed");
        Column(await attendance.DailyExcelAsync(Today), 1, "Not marked").Should().Contain("Class 2 - A");
        Column(await Services.StaffAttendance(w.F).RegisterExcelAsync(Dec), 2).Should().Contain("Nadia Khan");
        Column(await Services.Import(w.F).ExportAsync(new StudentFilter()), 2).Should().Contain(["Ali Raza", "Sara Ahmed", "Zara Bibi"]);
    }
}
