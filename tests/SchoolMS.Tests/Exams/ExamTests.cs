using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Common;
using SchoolMS.Application.Exams;
using SchoolMS.Application.Security;
using SchoolMS.Application.Students;
using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Staffing;
using SchoolMS.Domain.Students;
using SchoolMS.Tests.TestSupport;

namespace SchoolMS.Tests.Exams;

public class ExamTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>Class 5 with sections A and B; subjects English and Maths (100 marks, pass 50).</summary>
    private sealed record World(TestFactory F, Guid Session, Guid Next, Guid ClassId, Guid A, Guid B, Guid English, Guid Maths, Guid Class6A)
    {
        public async Task<Guid> AdmitAsync(string name, Guid section) =>
            await Services.Students(F).AdmitAsync(new AdmissionModel
            {
                SessionId = Session, SectionId = section,
                Student = new StudentEditModel { FullName = name, FatherName = "Khalid", Gender = Gender.Female, AdmissionDate = new(2026, 4, 1) },
                Guardian = new GuardianModel { Name = "Khalid", Relation = "Father", Mobile = $"0300-{Random.Shared.Next(1000000, 9999999)}" },
            });

        public async Task<Guid> TermAsync(string name, decimal weight)
        {
            var id = await Services.ExamSetup(F).SaveTermAsync(new ExamTermModel { SessionId = Session, Name = name, Weightage = weight });
            await Services.ExamSetup(F).SavePapersAsync(id, ClassId,
            [
                new PaperInput { SubjectId = English, SubjectName = "English", Included = true, TotalMarks = 100, PassingMarks = 50 },
                new PaperInput { SubjectId = Maths, SubjectName = "Maths", Included = true, TotalMarks = 100, PassingMarks = 50 },
            ]);
            return id;
        }

        public async Task MarkAsync(Guid term, Guid section, Guid subject, params (Guid Student, decimal? Marks)[] marks)
        {
            var sheet = await Services.Marks(F).SheetAsync(term, section, subject);
            await Services.Marks(F).SaveAsync(new SaveMarksRequest(sheet.PaperId, section,
                marks.Select(m => new MarkEntry(m.Student, m.Marks, m.Marks is null)).ToList()));
        }
    }

    private async Task<World> NewWorldAsync()
    {
        var f = database.CreateFactory(await database.CreateSchoolAsync(), clock: new FixedClock(new DateTime(2027, 3, 20, 5, 0, 0, DateTimeKind.Utc)));
        await using var db = f.CreateDb();
        var session = new AcademicSession { Name = "2026-27", StartDate = new(2026, 4, 1), EndDate = new(2027, 3, 31), IsActive = true };
        var next = new AcademicSession { Name = "2027-28", StartDate = new(2027, 4, 1), EndDate = new(2028, 3, 31) };
        var c5 = new SchoolClass { Name = "Class 5", DisplayOrder = 5 };
        var c6 = new SchoolClass { Name = "Class 6", DisplayOrder = 6 };
        Section a = new() { Name = "A" }, b = new() { Name = "B" }, c6a = new() { Name = "A" };
        c5.Sections.AddRange([a, b]);
        c6.Sections.Add(c6a);
        var english = new Subject { Name = "English" };
        var maths = new Subject { Name = "Maths" };
        db.AcademicSessions.AddRange(session, next);
        db.Classes.AddRange(c5, c6);
        db.Subjects.AddRange(english, maths);
        db.ClassSubjects.AddRange(new ClassSubject { Class = c5, Subject = english }, new ClassSubject { Class = c5, Subject = maths });
        await db.SaveChangesAsync();
        return new World(f, session.Id, next.Id, c5.Id, a.Id, b.Id, english.Id, maths.Id, c6a.Id);
    }

    [Fact]
    public async Task Marks_are_validated_and_saved_per_section()
    {
        var w = await NewWorldAsync();
        var sana = await w.AdmitAsync("Sana", w.A);
        var hira = await w.AdmitAsync("Hira", w.A);
        await w.AdmitAsync("Zara", w.B);
        var term = await w.TermAsync("First Term", 0);

        var sheet = await Services.Marks(w.F).SheetAsync(term, w.A, w.English);
        sheet.Rows.Select(r => r.Name).Should().BeEquivalentTo(["Sana", "Hira"]);
        sheet.TotalMarks.Should().Be(100);

        await FluentActions.Awaiting(() => w.MarkAsync(term, w.A, w.English, (sana, 101m)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("Sana: marks must be between 0 and 100.");
        await FluentActions.Awaiting(() => w.MarkAsync(term, w.A, w.English, (sana, 50.555m)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*two decimal places*");

        await w.MarkAsync(term, w.A, w.English, (sana, 88.5m), (hira, null));
        sheet = await Services.Marks(w.F).SheetAsync(term, w.A, w.English);
        sheet.Rows.Single(r => r.StudentId == sana).Obtained.Should().Be(88.5m);
        sheet.Rows.Single(r => r.StudentId == hira).IsAbsent.Should().BeTrue();

        // A blank entry clears the earlier mark.
        await Services.Marks(w.F).SaveAsync(new SaveMarksRequest(sheet.PaperId, w.A, [new MarkEntry(sana, null, false)]));
        (await Services.Marks(w.F).SheetAsync(term, w.A, w.English)).Rows.Single(r => r.StudentId == sana).IsSaved.Should().BeFalse();

        var subjects = await Services.Marks(w.F).SubjectsAsync(term, w.A);
        subjects.Select(s => (s.SubjectName, s.Entered, s.Students)).Should().Equal(("English", 1, 2), ("Maths", 0, 2));
    }

    [Fact]
    public async Task Published_results_lock_the_marks()
    {
        var w = await NewWorldAsync();
        var sana = await w.AdmitAsync("Sana", w.A);
        var term = await w.TermAsync("First Term", 0);
        await w.MarkAsync(term, w.A, w.English, (sana, 70m));
        await Services.ExamSetup(w.F).SetPublishedAsync(term, true);

        (await Services.Marks(w.F).SheetAsync(term, w.A, w.English)).IsLocked.Should().BeTrue();
        await FluentActions.Awaiting(() => w.MarkAsync(term, w.A, w.English, (sana, 75m)))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*published*read-only*");
        await FluentActions.Awaiting(() => Services.ExamSetup(w.F).SavePapersAsync(term, w.ClassId, []))
            .Should().ThrowAsync<BusinessRuleException>();

        await Services.ExamSetup(w.F).SetPublishedAsync(term, false);
        await w.MarkAsync(term, w.A, w.English, (sana, 75m));
    }

    [Fact]
    public async Task Teachers_only_enter_marks_for_their_own_subjects()
    {
        var w = await NewWorldAsync();
        var sana = await w.AdmitAsync("Sana", w.A);
        var term = await w.TermAsync("First Term", 0);
        await using (var db = w.F.CreateDb())
        {
            var t = new Staff { EmployeeNo = "EMP-001", FullName = "Nadia", IsTeacher = true, JoinDate = new(2020, 1, 1) };
            db.Staff.Add(t);
            db.TeacherAssignments.Add(new TeacherAssignment { SessionId = w.Session, SectionId = w.A, SubjectId = w.English, Staff = t });
            await db.SaveChangesAsync();
            w.F.User.StaffId = t.Id;
        }
        w.F.User.AllPermissions = false;
        w.F.User.Roles.Add(Roles.Teacher);
        w.F.User.Permissions.Add(Permissions.Exams.EnterMarks);
        w.F.User.Permissions.Add(Permissions.Exams.Results);

        (await Services.Marks(w.F).SubjectsAsync(term, w.A)).Select(s => s.SubjectName).Should().Equal("English");
        await w.MarkAsync(term, w.A, w.English, (sana, 60m));
        await FluentActions.Awaiting(() => w.MarkAsync(term, w.A, w.Maths, (sana, 60m))).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => Services.Marks(w.F).SubjectsAsync(term, w.B)).Should().ThrowAsync<ForbiddenException>();
        (await Services.Results(w.F).SectionAsync(term, w.Session, w.A)).Students.Should().ContainSingle();
        await FluentActions.Awaiting(() => Services.Results(w.F).SectionAsync(term, w.Session, w.B)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => Services.Results(w.F).GazetteExcelAsync(null, w.Session, w.B)).Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Section_results_have_grades_pass_fail_and_shared_positions()
    {
        var w = await NewWorldAsync();
        var sana = await w.AdmitAsync("Sana", w.A);
        var hira = await w.AdmitAsync("Hira", w.A);
        var amna = await w.AdmitAsync("Amna", w.A);
        var dua = await w.AdmitAsync("Dua", w.A);
        var zara = await w.AdmitAsync("Zara", w.B);
        var term = await w.TermAsync("First Term", 0);
        await w.MarkAsync(term, w.A, w.English, (sana, 90), (hira, 80), (amna, 95), (dua, 70));
        await w.MarkAsync(term, w.A, w.Maths, (sana, 80), (hira, 90), (amna, 40), (dua, null));
        await w.MarkAsync(term, w.B, w.English, (zara, 99));
        await w.MarkAsync(term, w.B, w.Maths, (zara, 99));

        var r = await Services.Results(w.F).SectionAsync(term, w.Session, w.A);
        r.Columns.Select(c => c.Name).Should().Equal("English", "Maths");
        r.Students.Should().HaveCount(4);
        var s = r.Students.Single(x => x.StudentId == sana);
        (s.Obtained, s.Total, s.Percent, s.Grade, s.Status).Should().Be((170m, 200m, 85m, "A", ResultStatus.Pass));
        s.SectionPosition.Should().Be(1);
        r.Students.Single(x => x.StudentId == hira).SectionPosition.Should().Be(1, "Sana and Hira both have 85%");
        s.ClassPosition.Should().Be(2, "Zara in section B has 99%");

        var amnaResult = r.Students.Single(x => x.StudentId == amna);
        amnaResult.Status.Should().Be(ResultStatus.Fail, "Maths 40 is below the passing 50 even though the total is 67.5%");
        amnaResult.SectionPosition.Should().Be(3);
        var duaResult = r.Students.Single(x => x.StudentId == dua);
        (duaResult.Percent, duaResult.Status, duaResult.SectionPosition).Should().Be((35m, ResultStatus.Fail, 4));
        duaResult.Subjects.Single(x => x.SubjectId == w.Maths).IsAbsent.Should().BeTrue();
        (r.Passed, r.Failed, r.Incomplete).Should().Be((2, 2, 0));

        var xlsx = await Services.Results(w.F).GazetteExcelAsync(term, w.Session, w.A);
        xlsx.Should().NotBeEmpty();
        var pdf = await Services.Results(w.F).ResultCardsPdfAsync(term, w.Session, w.A);
        pdf.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Students_with_missing_marks_are_incomplete_and_unranked()
    {
        var w = await NewWorldAsync();
        var sana = await w.AdmitAsync("Sana", w.A);
        var hira = await w.AdmitAsync("Hira", w.A);
        var term = await w.TermAsync("First Term", 0);
        await w.MarkAsync(term, w.A, w.English, (sana, 60), (hira, 90));
        await w.MarkAsync(term, w.A, w.Maths, (sana, 60));

        var r = await Services.Results(w.F).SectionAsync(term, w.Session, w.A);
        var h = r.Students.Single(x => x.StudentId == hira);
        (h.Status, h.Percent, h.SectionPosition).Should().Be((ResultStatus.Incomplete, null, null));
        r.Students.Single(x => x.StudentId == sana).SectionPosition.Should().Be(1);
    }

    [Fact]
    public async Task Annual_result_is_weighted_and_feeds_promotion()
    {
        var w = await NewWorldAsync();
        var sana = await w.AdmitAsync("Sana", w.A);
        var hira = await w.AdmitAsync("Hira", w.A);
        var mid = await w.TermAsync("Mid Term", 40);
        var final = await w.TermAsync("Final Term", 60);
        await FluentActions.Awaiting(() => Services.ExamSetup(w.F).SaveTermAsync(new ExamTermModel { SessionId = w.Session, Name = "Extra", Weightage = 10 }))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*110%*");

        // Sana: mid 60%, final 80% → 72%. Hira: Maths 30 at mid, 60 at final → weighted 48 < 50 fails.
        await w.MarkAsync(mid, w.A, w.English, (sana, 60), (hira, 90));
        await w.MarkAsync(mid, w.A, w.Maths, (sana, 60), (hira, 30));
        await w.MarkAsync(final, w.A, w.English, (sana, 80), (hira, 90));
        await w.MarkAsync(final, w.A, w.Maths, (sana, 80), (hira, 60));

        var annual = await Services.Results(w.F).SectionAsync(null, w.Session, w.A);
        var s = annual.Students.Single(x => x.StudentId == sana);
        (s.Percent, s.Grade, s.Status).Should().Be((72m, "B", ResultStatus.Pass));
        s.Subjects.Select(x => x.Obtained).Should().Equal(72m, 72m);
        var h = annual.Students.Single(x => x.StudentId == hira);
        h.Subjects.Single(x => x.SubjectId == w.Maths).Obtained.Should().Be(48m);
        h.Percent.Should().Be(69m, "mid 60% × 0.4 + final 75% × 0.6");
        h.Status.Should().Be(ResultStatus.Fail);
        annual.IsPublished.Should().BeFalse();
        (await Services.Results(w.F).ResultCardsPdfAsync(null, w.Session, w.A, [sana])).Should().NotBeEmpty();

        var preview = await Services.PromotionWithResults(w.F).PlanAsync(w.Session, w.A, w.Next);
        preview.Candidates.Single(x => x.StudentId == sana).Passed.Should().BeTrue();
        preview.Candidates.Single(x => x.StudentId == hira).Passed.Should().BeFalse();

        var summary = await Services.Results(w.F).StudentSummaryAsync(sana);
        summary.Terms.Select(t => t.Result!.Percent).Should().Equal(60m, 80m);
        summary.Annual!.Percent.Should().Be(72m);
    }

    [Fact]
    public async Task Remarks_and_grade_scale_can_be_customised()
    {
        var w = await NewWorldAsync();
        var sana = await w.AdmitAsync("Sana", w.A);
        var term = await w.TermAsync("First Term", 0);
        await w.MarkAsync(term, w.A, w.English, (sana, 45));
        await w.MarkAsync(term, w.A, w.Maths, (sana, 45));

        await Services.ExamSetup(w.F).SaveSettingsAsync(new ExamSettingsModel
        {
            PassPercent = 40, FailIfAnySubjectFails = false,
            Scale = [new() { Grade = "A", MinPercent = 80 }, new() { Grade = "B", MinPercent = 40, Remarks = "Satisfactory" }, new() { Grade = "F", MinPercent = 0 }],
        });
        var r = (await Services.Results(w.F).SectionAsync(term, w.Session, w.A)).Students.Single();
        (r.Grade, r.GradeRemarks, r.Status).Should().Be(("B", "Satisfactory", ResultStatus.Pass));

        await Services.Results(w.F).SaveRemarksAsync(term, w.A, new Dictionary<Guid, string?> { [sana] = "Works hard; needs more reading." });
        (await Services.Results(w.F).RemarksAsync(term, w.A)).Single().Remarks.Should().Be("Works hard; needs more reading.");

        await FluentActions.Awaiting(() => Services.ExamSetup(w.F).SaveSettingsAsync(new ExamSettingsModel { Scale = [new() { Grade = "A", MinPercent = 80 }] }))
            .Should().ThrowAsync<FluentValidation.ValidationException>();
    }
}
