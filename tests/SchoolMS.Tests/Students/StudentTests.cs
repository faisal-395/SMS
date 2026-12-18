using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Application.Students;
using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Staffing;
using SchoolMS.Domain.Students;
using SchoolMS.Infrastructure.Excel;
using SchoolMS.Tests.TestSupport;

namespace SchoolMS.Tests.Students;

public class StudentTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>A school with sessions 2025-26 and 2026-27 (active) and classes Class 1 (A, B), Class 2 (A), Class 10 (A, final).</summary>
    private sealed record World(TestFactory F, Guid PrevSession, Guid Session, Guid C1A, Guid C1B, Guid C2A, Guid C10A, Guid C1, Guid C2);

    private async Task<World> NewWorldAsync()
    {
        var f = database.CreateFactory(await database.CreateSchoolAsync());
        await using var db = f.CreateDb();
        var prev = new AcademicSession { Name = "2025-26", StartDate = new(2025, 4, 1), EndDate = new(2026, 3, 31) };
        var cur = new AcademicSession { Name = "2026-27", StartDate = new(2026, 4, 1), EndDate = new(2027, 3, 31), IsActive = true };
        var c1 = new SchoolClass { Name = "Class 1", DisplayOrder = 1 };
        var c2 = new SchoolClass { Name = "Class 2", DisplayOrder = 2 };
        var c10 = new SchoolClass { Name = "Class 10", DisplayOrder = 10 };
        Section a1 = new() { Name = "A" }, b1 = new() { Name = "B" }, a2 = new() { Name = "A" }, a10 = new() { Name = "A" };
        c1.Sections.AddRange([a1, b1]); c2.Sections.Add(a2); c10.Sections.Add(a10);
        db.AcademicSessions.AddRange(prev, cur);
        db.Classes.AddRange(c1, c2, c10);
        await db.SaveChangesAsync();
        return new World(f, prev.Id, cur.Id, a1.Id, b1.Id, a2.Id, a10.Id, c1.Id, c2.Id);
    }

    private static AdmissionModel Admission(World w, string name, string mobile = "0300-1111111", string? cnic = null, Guid? section = null, Guid? session = null) => new()
    {
        SessionId = session ?? w.Session,
        SectionId = section ?? w.C1A,
        Student = new StudentEditModel { FullName = name, FatherName = "Muhammad Aslam", Gender = Gender.Male, AdmissionDate = new(2026, 4, 1) },
        Guardian = new GuardianModel { Name = "Muhammad Aslam", Relation = "Father", Mobile = mobile, Cnic = cnic },
    };

    [Fact]
    public async Task Admission_numbers_are_sequential_with_the_school_prefix()
    {
        var w = await NewWorldAsync();
        var svc = Services.Students(w.F);
        var a = await svc.AdmitAsync(Admission(w, "Ali", "0300-1000001"));
        var b = await svc.AdmitAsync(Admission(w, "Bilal", "0300-1000002"));

        var pa = await svc.GetProfileAsync(a);
        var pb = await svc.GetProfileAsync(b);
        pa.Student.AdmissionNo.Should().Be("ADM-0001");
        pb.Student.AdmissionNo.Should().Be("ADM-0002");
        pa.CurrentEnrollment!.RollNo.Should().Be("1");
        pb.CurrentEnrollment!.RollNo.Should().Be("2");
        pa.FamilyCode.Should().NotBe(pb.FamilyCode);
    }

    [Fact]
    public async Task Manual_admission_number_must_be_unique()
    {
        var w = await NewWorldAsync();
        var svc = Services.Students(w.F);
        var m = Admission(w, "Ali"); m.Student.AdmissionNo = "old-17";
        await svc.AdmitAsync(m);
        var dup = Admission(w, "Bilal", "0300-2222222"); dup.Student.AdmissionNo = "OLD-17";
        await FluentActions.Awaiting(() => svc.AdmitAsync(dup)).Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task Sibling_is_found_by_mobile_or_cnic_and_shares_the_family()
    {
        var w = await NewWorldAsync();
        var svc = Services.Students(w.F);
        var first = await svc.AdmitAsync(Admission(w, "Ali", "0300-1234567", "35202-1234567-1"));

        var byMobile = await svc.FindFamilyAsync(null, "03001234567");
        var byCnic = await svc.FindFamilyAsync("3520212345671", null);
        byMobile.Should().NotBeNull();
        byCnic!.FamilyId.Should().Be(byMobile!.FamilyId);
        byMobile.Students.Should().ContainSingle(s => s.Id == first);

        var sib = Admission(w, "Fatima", "0300-1234567", section: w.C2A);
        sib.ExistingFamilyId = byMobile.FamilyId;
        var second = await svc.AdmitAsync(sib);

        var profile = await svc.GetProfileAsync(second);
        profile.Siblings.Should().ContainSingle(s => s.Id == first);
        await using var db = w.F.CreateDb();
        (await db.Families.CountAsync()).Should().Be(1);
        (await db.Guardians.CountAsync()).Should().Be(1, "siblings share the guardian record");
    }

    [Fact]
    public async Task Licence_student_limit_blocks_new_admissions()
    {
        var w = await NewWorldAsync();
        w.F.License.MaxStudents = 1;
        var svc = Services.Students(w.F);
        await svc.AdmitAsync(Admission(w, "Ali"));
        await FluentActions.Awaiting(() => svc.AdmitAsync(Admission(w, "Bilal", "0300-9999999")))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*licen*");
    }

    [Fact]
    public async Task Duplicate_roll_number_in_a_section_is_rejected()
    {
        var w = await NewWorldAsync();
        var svc = Services.Students(w.F);
        var a = Admission(w, "Ali"); a.RollNo = "5";
        await svc.AdmitAsync(a);
        var b = Admission(w, "Bilal", "0300-7777777"); b.RollNo = "5";
        await FluentActions.Awaiting(() => svc.AdmitAsync(b)).Should().ThrowAsync<BusinessRuleException>();
        (await svc.NextRollNoAsync(w.Session, w.C1A)).Should().Be("6");
    }

    [Fact]
    public async Task Withdrawal_with_dues_needs_acknowledgement_and_issues_a_certificate()
    {
        var w = await NewWorldAsync();
        var id = await Services.Students(w.F).AdmitAsync(Admission(w, "Ali"));
        var svc = Services.Withdrawals(w.F, dues: 4500);

        var model = new WithdrawalModel { StudentId = id, Reason = "Shifted to another city" };
        await FluentActions.Awaiting(() => svc.WithdrawAsync(model)).Should().ThrowAsync<BusinessRuleException>().WithMessage("*outstanding*");

        model.AcknowledgeDues = true;
        await svc.WithdrawAsync(model);

        var p = await Services.Students(w.F).GetProfileAsync(id);
        p.Status.Should().Be(StudentStatus.Withdrawn);
        p.Withdrawal!.SlcNo.Should().Be("SLC-0001");
        p.Withdrawal.OutstandingDues.Should().Be(4500);
        p.Withdrawal.LastClass.Should().Be("Class 1 - A");

        await svc.ReadmitAsync(id);
        (await Services.Students(w.F).GetProfileAsync(id)).Status.Should().Be(StudentStatus.Active);
    }

    [Fact]
    public async Task Withdrawal_writes_audit_rows()
    {
        var w = await NewWorldAsync();
        var id = await Services.Students(w.F).AdmitAsync(Admission(w, "Ali"));
        await Services.Withdrawals(w.F).WithdrawAsync(new WithdrawalModel { StudentId = id });
        await using var db = w.F.CreateDb();
        (await db.AuditLogs.CountAsync(a => a.EntityId == id && a.EntityName == nameof(Student))).Should().BeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task Promotion_moves_passed_students_up_and_keeps_detained_in_the_same_class()
    {
        var w = await NewWorldAsync();
        var students = Services.Students(w.F);
        var ali = await students.AdmitAsync(Admission(w, "Ali", "0300-1000001", session: w.PrevSession));
        var bilal = await students.AdmitAsync(Admission(w, "Bilal", "0300-1000002", session: w.PrevSession, section: w.C1B));
        var hamza = await students.AdmitAsync(Admission(w, "Hamza", "0300-1000003", session: w.PrevSession));

        // Bilal sits in 1-B: Hamza failed; plan defaults follow results.
        var svc = Services.Promotion(w.F, new Dictionary<Guid, bool> { [hamza] = false, [ali] = true });
        var plan = await svc.PlanAsync(w.PrevSession, w.C1A, w.Session);
        plan.SuggestedTargetClassId.Should().Be(w.C2);
        plan.Candidates.Single(c => c.StudentId == ali).Decision.Should().Be(PromotionDecision.Promote);
        plan.Candidates.Single(c => c.StudentId == hamza).Decision.Should().Be(PromotionDecision.Detain);

        var result = await svc.PromoteAsync(new PromotionRequest(w.PrevSession, w.C1A, w.Session, w.C2A,
            plan.Candidates.Select(c => (c.StudentId, c.Decision)).ToList()));
        result.Should().Be(new PromotionResult(1, 1, 0, 0));

        await using var db = w.F.CreateDb();
        var enrolled = await db.Enrollments.Where(e => e.SessionId == w.Session).ToDictionaryAsync(e => e.StudentId);
        enrolled[ali].SectionId.Should().Be(w.C2A);
        enrolled[hamza].SectionId.Should().Be(w.C1A, "detained students repeat the class in the same section");
        enrolled.Should().NotContainKey(bilal);

        // Running it again skips students already moved.
        var again = await svc.PlanAsync(w.PrevSession, w.C1A, w.Session);
        again.Candidates.Should().OnlyContain(c => c.AlreadyEnrolled && c.Decision == PromotionDecision.Skip);
    }

    [Fact]
    public async Task Final_class_graduates_students()
    {
        var w = await NewWorldAsync();
        var id = await Services.Students(w.F).AdmitAsync(Admission(w, "Ali", session: w.PrevSession, section: w.C10A));
        var svc = Services.Promotion(w.F);
        var plan = await svc.PlanAsync(w.PrevSession, w.C10A, w.Session);
        plan.IsFinalClass.Should().BeTrue();
        await svc.PromoteAsync(new PromotionRequest(w.PrevSession, w.C10A, w.Session, null, [(id, PromotionDecision.Graduate)]));
        (await Services.Students(w.F).GetProfileAsync(id)).Status.Should().Be(StudentStatus.Graduated);
    }

    [Fact]
    public async Task Promotion_needs_a_different_target_session()
    {
        var w = await NewWorldAsync();
        var svc = Services.Promotion(w.F);
        await FluentActions.Awaiting(() => svc.PromoteAsync(new PromotionRequest(w.Session, w.C1A, w.Session, w.C2A, [])))
            .Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task Teachers_only_see_students_in_their_sections()
    {
        var w = await NewWorldAsync();
        var students = Services.Students(w.F);
        var ali = await students.AdmitAsync(Admission(w, "Ali", "0300-1000001", section: w.C1A));
        var bilal = await students.AdmitAsync(Admission(w, "Bilal", "0300-1000002", section: w.C1B));
        await students.AdmitAsync(Admission(w, "Hamza", "0300-1000003", section: w.C2A));

        Guid staffId;
        await using (var db = w.F.CreateDb())
        {
            var t = new Staff { EmployeeNo = "EMP-001", FullName = "Ayesha", IsTeacher = true, JoinDate = new(2020, 1, 1) };
            db.Staff.Add(t);
            await db.SaveChangesAsync();
            staffId = t.Id;
            var subject = new Subject { Name = "English" };
            db.Subjects.Add(subject);
            db.TeacherAssignments.Add(new TeacherAssignment { SessionId = w.Session, SectionId = w.C2A, SubjectId = subject.Id, StaffId = staffId });
            var b = await db.Sections.FirstAsync(s => s.Id == w.C1B);
            b.ClassTeacherId = staffId;
            await db.SaveChangesAsync();
        }

        w.F.User.AllPermissions = false;
        w.F.User.Roles.Add(Roles.Teacher);
        w.F.User.Permissions.Add(Permissions.Students.View);
        w.F.User.StaffId = staffId;

        var page = await students.SearchAsync(new StudentFilter(), new PageRequest(PageSize: 50));
        page.Items.Select(i => i.FullName).Should().BeEquivalentTo(["Bilal", "Hamza"]);
        (await students.SearchAsync(new StudentFilter(SectionId: w.C1A), new PageRequest())).Items.Should().BeEmpty();

        // Lookups by id (photo and document downloads) are scoped too.
        var docs = new StudentDocumentService(w.F, w.F.User, Services.Paths, Services.Scope(w.F));
        await FluentActions.Awaiting(() => students.GetPhotoFileAsync(ali)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => docs.ListAsync(ali)).Should().ThrowAsync<ForbiddenException>();
        (await docs.ListAsync(bilal)).Should().BeEmpty();
        (await students.GetPhotoFileAsync(bilal)).Should().BeNull();
    }

    [Fact]
    public async Task Users_without_admit_permission_cannot_admit()
    {
        var w = await NewWorldAsync();
        w.F.User.AllPermissions = false;
        w.F.User.Permissions.Add(Permissions.Students.View);
        await FluentActions.Awaiting(() => Services.Students(w.F).AdmitAsync(Admission(w, "Ali")))
            .Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Import_validates_rows_and_groups_siblings_into_families()
    {
        var w = await NewWorldAsync();
        var excel = new ExcelService();
        var cols = StudentImportService.Columns;
        object?[] Row(params (string Col, object? Value)[] values)
        {
            var r = new object?[cols.Length];
            foreach (var (c, v) in values) r[Array.IndexOf(cols, c)] = v;
            return r;
        }
        var bytes = excel.Write(new ExcelSheet("Students", cols, new List<IReadOnlyList<object?>>
        {
            Row(("Student Name", "Ali Raza"), ("Father Name", "Tariq"), ("Gender", "Male"), ("Class", "Class 1"), ("Section", "A"), ("Guardian Mobile", "0300-5555555"), ("Guardian CNIC", "35202-7777777-1")),
            Row(("Student Name", "Sara Raza"), ("Father Name", "Tariq"), ("Gender", "Female"), ("Class", "2"), ("Guardian Mobile", "03005555555")),
            Row(("Student Name", "Umar"), ("Father Name", "Khalid"), ("Gender", "M"), ("Class", "Class 2"), ("Guardian Mobile", "0321-1231231"), ("Date of Birth", "15/08/2019")),
        }));

        var svc = Services.Import(w.F);
        var preview = await svc.PreviewAsync(new MemoryStream(bytes), w.Session);
        preview.ErrorCount.Should().Be(0, string.Join(" | ", preview.Rows.SelectMany(r => r.Errors)));
        preview.Rows[2].Admission.Student.DateOfBirth.Should().Be(new DateOnly(2019, 8, 15));

        (await svc.ImportAsync(preview)).Should().Be(3);
        await using var db = w.F.CreateDb();
        (await db.Students.CountAsync()).Should().Be(3);
        (await db.Families.CountAsync()).Should().Be(2, "Ali and Sara share a guardian mobile");

        var bad = excel.Write(new ExcelSheet("Students", cols, new List<IReadOnlyList<object?>>
        {
            Row(("Student Name", "X"), ("Father Name", "Y"), ("Gender", "Male"), ("Class", "Class 9"), ("Guardian Mobile", "12345")),
            Row(("Father Name", "Y"), ("Gender", "Robot"), ("Class", "Class 1"), ("Guardian Mobile", "0300-5555555")),
        }));
        var badPreview = await svc.PreviewAsync(new MemoryStream(bad), w.Session);
        badPreview.ErrorCount.Should().Be(2);
        badPreview.Rows[0].Errors.Should().Contain(e => e.Contains("Class 9")).And.Contain(e => e.Contains("Mobile"));
        badPreview.Rows[1].Errors.Should().Contain(e => e.Contains("Gender", StringComparison.OrdinalIgnoreCase));
        await FluentActions.Awaiting(() => svc.ImportAsync(badPreview)).Should().ThrowAsync<BusinessRuleException>();
    }
}
