using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Academics;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Application.Staffing;
using SchoolMS.Tests.TestSupport;

namespace SchoolMS.Tests.Academics;

public class SchoolSetupTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private async Task<TestFactory> NewSchoolAsync() => database.CreateFactory(await database.CreateSchoolAsync());

    [Fact]
    public async Task Only_one_session_is_active()
    {
        var f = await NewSchoolAsync();
        var svc = Services.Sessions(f);
        var a = await svc.SaveAsync(new SessionModel { Name = "2025-26", StartDate = new(2025, 4, 1), EndDate = new(2026, 3, 31), IsActive = true });
        var b = await svc.SaveAsync(new SessionModel { Name = "2026-27", StartDate = new(2026, 4, 1), EndDate = new(2027, 3, 31), IsActive = true });

        var list = await svc.ListAsync();
        list.Single(s => s.IsActive).Id.Should().Be(b);

        await svc.SetActiveAsync(a);
        (await svc.GetActiveAsync())!.Id.Should().Be(a);
        (await svc.ListAsync()).Count(s => s.IsActive).Should().Be(1);
    }

    [Fact]
    public async Task Sessions_cannot_overlap_or_end_before_start()
    {
        var f = await NewSchoolAsync();
        var svc = Services.Sessions(f);
        await svc.SaveAsync(new SessionModel { Name = "2026-27", StartDate = new(2026, 4, 1), EndDate = new(2027, 3, 31) });

        var overlap = () => svc.SaveAsync(new SessionModel { Name = "X", StartDate = new(2027, 1, 1), EndDate = new(2027, 12, 31) });
        await overlap.Should().ThrowAsync<BusinessRuleException>().WithMessage("*overlap*");

        var backwards = () => svc.SaveAsync(new SessionModel { Name = "Y", StartDate = new(2030, 4, 1), EndDate = new(2030, 1, 1) });
        await backwards.Should().ThrowAsync<FluentValidation.ValidationException>();
    }

    [Fact]
    public async Task Active_session_cannot_be_deleted()
    {
        var f = await NewSchoolAsync();
        var svc = Services.Sessions(f);
        var id = await svc.SaveAsync(new SessionModel { Name = "2026-27", StartDate = new(2026, 4, 1), EndDate = new(2027, 3, 31), IsActive = true });
        await FluentActions.Awaiting(() => svc.DeleteAsync(id)).Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task Standard_classes_are_added_in_promotion_order_and_can_be_reordered()
    {
        var f = await NewSchoolAsync();
        var svc = Services.Classes(f);
        (await svc.AddStandardClassesAsync()).Should().Be(13);
        (await svc.AddStandardClassesAsync()).Should().Be(0, "it is idempotent");

        var classes = await svc.ListAsync();
        classes.Select(c => c.Name).Should().Equal(ClassService.StandardClasses);
        classes.Should().AllSatisfy(c => c.Sections.Should().ContainSingle(s => s.Name == "A"));

        await svc.MoveAsync(classes[1].Id, up: true);
        (await svc.ListAsync()).Select(c => c.Name).Take(2).Should().Equal("Nursery", "Playgroup");
    }

    [Fact]
    public async Task Section_names_are_unique_per_class_and_upper_cased()
    {
        var f = await NewSchoolAsync();
        var svc = Services.Classes(f);
        var classId = await svc.SaveClassAsync(new ClassModel { Name = "Class 1" });
        await svc.SaveSectionAsync(new SectionModel { ClassId = classId, Name = "a" });

        (await svc.ListAsync()).Single().Sections.Single().Name.Should().Be("A");
        await FluentActions.Awaiting(() => svc.SaveSectionAsync(new SectionModel { ClassId = classId, Name = "A" }))
            .Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task Class_with_sections_cannot_be_deleted()
    {
        var f = await NewSchoolAsync();
        var svc = Services.Classes(f);
        var classId = await svc.SaveClassAsync(new ClassModel { Name = "Class 2" });
        var sectionId = await svc.SaveSectionAsync(new SectionModel { ClassId = classId, Name = "A" });
        await FluentActions.Awaiting(() => svc.DeleteClassAsync(classId)).Should().ThrowAsync<BusinessRuleException>();

        await svc.DeleteSectionAsync(sectionId);
        await svc.DeleteClassAsync(classId);
        (await svc.ListAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Class_subjects_can_be_set_removed_and_re_added()
    {
        var f = await NewSchoolAsync();
        var classes = Services.Classes(f);
        var subjects = Services.Subjects(f);
        var classId = await classes.SaveClassAsync(new ClassModel { Name = "Class 3" });
        await subjects.AddCommonSubjectsAsync();
        var all = await subjects.ListAsync();
        var eng = all.Single(s => s.Name == "English").Id;
        var urd = all.Single(s => s.Name == "Urdu").Id;

        await classes.SetSubjectsAsync(classId, [eng, urd]);
        await classes.SetSubjectsAsync(classId, [eng]);
        await classes.SetSubjectsAsync(classId, [eng, urd]);
        (await classes.GetSubjectIdsAsync(classId)).Should().BeEquivalentTo([eng, urd]);
    }

    [Fact]
    public async Task Teacher_assignment_requires_subject_taught_in_class_and_is_unique()
    {
        var f = await NewSchoolAsync();
        var (sessionId, sectionId, english, maths, teacherA, teacherB) = await ArrangeAsync(f);
        var svc = Services.Assignments(f);

        await FluentActions.Awaiting(() => svc.SaveAsync(new TeacherAssignmentModel { SessionId = sessionId, SectionId = sectionId, SubjectId = maths, StaffId = teacherA }))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*not taught*");

        await svc.SaveAsync(new TeacherAssignmentModel { SessionId = sessionId, SectionId = sectionId, SubjectId = english, StaffId = teacherA });
        await FluentActions.Awaiting(() => svc.SaveAsync(new TeacherAssignmentModel { SessionId = sessionId, SectionId = sectionId, SubjectId = english, StaffId = teacherB }))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*already teaches*");
    }

    [Fact]
    public async Task Teachers_only_see_their_assigned_sections_and_subjects()
    {
        var f = await NewSchoolAsync();
        var (sessionId, sectionId, english, _, teacherA, teacherB) = await ArrangeAsync(f);
        await Services.Assignments(f).SaveAsync(new TeacherAssignmentModel { SessionId = sessionId, SectionId = sectionId, SubjectId = english, StaffId = teacherA });

        f.User.Roles.Add(Roles.Teacher);
        f.User.StaffId = teacherA;
        var scope = Services.Scope(f);
        scope.IsRestricted.Should().BeTrue();
        (await scope.AllowedSectionIdsAsync(sessionId)).Should().BeEquivalentTo([sectionId]);
        (await scope.AllowedSubjectIdsAsync(sessionId, sectionId)).Should().BeEquivalentTo([english]);

        f.User.StaffId = teacherB;
        (await scope.AllowedSectionIdsAsync(sessionId)).Should().BeEmpty();
        await FluentActions.Awaiting(() => scope.EnsureSectionAsync(sessionId, sectionId)).Should().ThrowAsync<ForbiddenException>();

        f.User.Roles.Add(Roles.Principal);
        scope.IsRestricted.Should().BeFalse();
        (await scope.AllowedSectionIdsAsync(sessionId)).Should().BeNull();
    }

    [Fact]
    public async Task Services_refuse_users_without_permission()
    {
        var f = await NewSchoolAsync();
        f.User.AllPermissions = false;
        await FluentActions.Awaiting(() => Services.Classes(f).SaveClassAsync(new ClassModel { Name = "X" }))
            .Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Employee_numbers_are_generated_and_unique()
    {
        var f = await NewSchoolAsync();
        var staff = Services.Staff(f);
        await staff.SaveAsync(new StaffModel { FullName = "Ali Raza" });
        await staff.SaveAsync(new StaffModel { FullName = "Sara Khan" });
        (await staff.ListAsync()).Select(s => s.EmployeeNo).Should().BeEquivalentTo(["EMP-001", "EMP-002"]);
        await FluentActions.Awaiting(() => staff.SaveAsync(new StaffModel { FullName = "Dup", EmployeeNo = "emp-001" }))
            .Should().ThrowAsync<BusinessRuleException>();
    }

    private static async Task<(Guid Session, Guid Section, Guid English, Guid Maths, Guid TeacherA, Guid TeacherB)> ArrangeAsync(TestFactory f)
    {
        var sessionId = await Services.Sessions(f).SaveAsync(new SessionModel { Name = "2026-27", StartDate = new(2026, 4, 1), EndDate = new(2027, 3, 31), IsActive = true });
        var classes = Services.Classes(f);
        var classId = await classes.SaveClassAsync(new ClassModel { Name = "Class 4" });
        var sectionId = await classes.SaveSectionAsync(new SectionModel { ClassId = classId, Name = "A" });
        var english = await Services.Subjects(f).SaveAsync(new SubjectModel { Name = "English" });
        var maths = await Services.Subjects(f).SaveAsync(new SubjectModel { Name = "Mathematics" });
        await classes.SetSubjectsAsync(classId, [english]);
        var staff = Services.Staff(f);
        var a = await staff.SaveAsync(new StaffModel { FullName = "Teacher A" });
        var b = await staff.SaveAsync(new StaffModel { FullName = "Teacher B" });
        return (sessionId, sectionId, english, maths, a, b);
    }
}

public class ValidationHelperTests
{
    [Theory]
    [InlineData("0300-1234567", "03001234567")]
    [InlineData("+92 300 1234567", "03001234567")]
    [InlineData("00923001234567", "03001234567")]
    public void Normalises_mobile(string input, string expected) => Validation.NormaliseMobile(input).Should().Be(expected);

    [Theory]
    [InlineData("3520212345671", "35202-1234567-1")]
    [InlineData("35202-1234567-1", "35202-1234567-1")]
    public void Normalises_cnic(string input, string expected) => Validation.NormaliseCnic(input).Should().Be(expected);

    [Theory]
    [InlineData("0300-1234567", true)]
    [InlineData("03001234567", true)]
    [InlineData("+923001234567", true)]
    [InlineData("042-1234567", false)]
    public void Mobile_pattern(string input, bool ok) =>
        System.Text.RegularExpressions.Regex.IsMatch(input, Validation.MobilePattern).Should().Be(ok);
}
