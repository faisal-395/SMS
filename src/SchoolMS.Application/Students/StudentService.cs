using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Academics;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Students;
using SchoolMS.Licensing;

namespace SchoolMS.Application.Students;

public sealed class StudentService(
    IAppDbContextFactory dbFactory,
    ICurrentUser user,
    ISequenceGenerator sequences,
    ILicenseService license,
    AccessScope scope,
    StoragePaths paths,
    IValidator<AdmissionModel> admissionValidator,
    IValidator<StudentEditModel> studentValidator,
    IValidator<GuardianModel> guardianValidator)
{
    public const long MaxPhotoBytes = 2 * 1024 * 1024;

    public async Task<Guid?> ActiveSessionIdAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.AcademicSessions.Where(s => s.IsActive).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
    }

    // ---------------------------------------------------------------- search

    public async Task<PagedResult<StudentListRow>> SearchAsync(StudentFilter filter, PageRequest page, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.View);
        await using var db = dbFactory.Create();
        var sessionId = filter.SessionId ?? await db.AcademicSessions.Where(s => s.IsActive).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct) ?? Guid.Empty;
        var allowed = await scope.AllowedSectionIdsAsync(sessionId, ct);

        var q = from s in db.Students.AsNoTracking()
                let e = s.Enrollments.Where(x => x.SessionId == sessionId && !x.IsDeleted).FirstOrDefault()
                select new { s, e };

        if (filter.Status is { } status) q = q.Where(x => x.s.Status == status);
        if (filter.FamilyId is { } familyId) q = q.Where(x => x.s.FamilyId == familyId);
        if (filter.SectionId is { } sectionId) q = q.Where(x => x.e != null && x.e.SectionId == sectionId);
        else if (filter.ClassId is { } classId) q = q.Where(x => x.e != null && x.e.Section!.ClassId == classId);
        if (allowed is not null) q = q.Where(x => x.e != null && allowed.Contains(x.e.SectionId));

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim().ToLower();
            var mobile = Validation.NormaliseMobile(filter.Search) ?? "~";
            q = q.Where(x => x.s.FullName.ToLower().Contains(term)
                             || x.s.FatherName.ToLower().Contains(term)
                             || x.s.AdmissionNo.ToLower().Contains(term)
                             || (x.s.Guardian!.Mobile != null && x.s.Guardian.Mobile.Contains(mobile))
                             || x.s.Family!.Code.ToLower() == term);
        }

        var total = await q.CountAsync(ct);
        var ordered = page.SortBy switch
        {
            "AdmissionNo" => page.Descending ? q.OrderByDescending(x => x.s.AdmissionNo) : q.OrderBy(x => x.s.AdmissionNo),
            "FullName" => page.Descending ? q.OrderByDescending(x => x.s.FullName) : q.OrderBy(x => x.s.FullName),
            _ => q.OrderBy(x => x.e == null ? 999 : x.e.Section!.Class!.DisplayOrder).ThenBy(x => x.e!.Section!.Name).ThenBy(x => x.s.FullName),
        };
        var items = await ordered.Page(page)
            .Select(x => new StudentListRow(x.s.Id, x.s.AdmissionNo, x.s.FullName, x.s.FatherName, x.s.Gender,
                x.e != null ? x.e.Section!.Class!.Name : null, x.e != null ? x.e.Section!.Name : null, x.e != null ? x.e.SectionId : null,
                x.e != null ? x.e.RollNo : null, x.s.Guardian!.Mobile, x.s.Status, x.s.PhotoPath, x.s.Family!.Code))
            .ToListAsync(ct);
        return new PagedResult<StudentListRow>(items, total);
    }

    // ---------------------------------------------------------------- profile

    public async Task<StudentProfile> GetProfileAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var s = await db.Students.AsNoTracking().Include(x => x.Guardian).Include(x => x.Family)
            .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Student");

        var enrollments = await db.Enrollments.AsNoTracking().Where(e => e.StudentId == id)
            .OrderByDescending(e => e.Session!.StartDate)
            .Select(e => new EnrollmentRow(e.Id, e.SessionId, e.Session!.Name, e.SectionId, e.Section!.Class!.Name, e.Section.Name, e.RollNo, e.Session.IsActive))
            .ToListAsync(ct);

        if (scope.IsRestricted)
        {
            var current = enrollments.FirstOrDefault(e => e.IsActiveSession);
            if (current is null) throw new ForbiddenException();
            await scope.EnsureSectionAsync(current.SessionId, current.SectionId, ct);
        }

        var activeSessionId = enrollments.FirstOrDefault(e => e.IsActiveSession)?.SessionId
                              ?? await db.AcademicSessions.Where(x => x.IsActive).Select(x => x.Id).FirstOrDefaultAsync(ct);
        var siblings = await db.Students.AsNoTracking().Where(x => x.FamilyId == s.FamilyId && x.Id != id)
            .Select(x => new SiblingRow(x.Id, x.AdmissionNo, x.FullName,
                x.Enrollments.Where(e => e.SessionId == activeSessionId && !e.IsDeleted).Select(e => e.Section!.Class!.Name + " - " + e.Section.Name).FirstOrDefault(),
                x.Status))
            .ToListAsync(ct);
        var withdrawal = await db.Withdrawals.AsNoTracking().Where(w => w.StudentId == id).OrderByDescending(w => w.CreatedAt)
            .Select(w => new WithdrawalRow(w.Id, w.WithdrawalDate, w.Reason, w.Remarks, w.Conduct, w.SlcNo, w.LastClass, w.OutstandingDues))
            .FirstOrDefaultAsync(ct);

        return new StudentProfile
        {
            Id = s.Id,
            Status = s.Status,
            PhotoPath = s.PhotoPath,
            FamilyId = s.FamilyId,
            FamilyCode = s.Family!.Code,
            Student = new StudentEditModel
            {
                Id = s.Id, AdmissionNo = s.AdmissionNo, AdmissionDate = s.AdmissionDate, FullName = s.FullName, FatherName = s.FatherName,
                Gender = s.Gender, DateOfBirth = s.DateOfBirth, BFormNo = s.BFormNo, Religion = s.Religion, Address = s.Address,
                PreviousSchool = s.PreviousSchool, BloodGroup = s.BloodGroup,
            },
            Guardian = ToModel(s.Guardian!),
            Enrollments = enrollments,
            Siblings = siblings,
            Withdrawal = s.Status == StudentStatus.Withdrawn ? withdrawal : null,
        };
    }

    // ---------------------------------------------------------------- admission

    /// <summary>Finds an existing family by guardian CNIC or mobile (for sibling admissions).</summary>
    public async Task<FamilyMatch?> FindFamilyAsync(string? cnic, string? mobile, CancellationToken ct = default)
    {
        var c = Validation.NormaliseCnic(cnic);
        var m = Validation.NormaliseMobile(mobile);
        if (c is null && m is null) return null;
        await using var db = dbFactory.Create();
        var guardian = await db.Guardians.AsNoTracking().Include(g => g.Family)
            .Where(g => (c != null && g.Cnic == c) || (m != null && g.Mobile == m))
            .OrderByDescending(g => g.CreatedAt).FirstOrDefaultAsync(ct);
        if (guardian is null) return null;
        var activeSessionId = await db.AcademicSessions.Where(x => x.IsActive).Select(x => x.Id).FirstOrDefaultAsync(ct);
        var students = await db.Students.AsNoTracking().Where(s => s.FamilyId == guardian.FamilyId)
            .Select(x => new SiblingRow(x.Id, x.AdmissionNo, x.FullName,
                x.Enrollments.Where(e => e.SessionId == activeSessionId && !e.IsDeleted).Select(e => e.Section!.Class!.Name + " - " + e.Section.Name).FirstOrDefault(),
                x.Status))
            .ToListAsync(ct);
        return new FamilyMatch(guardian.FamilyId, guardian.Family!.Code, ToModel(guardian), students);
    }

    public async Task<string> NextRollNoAsync(Guid sessionId, Guid sectionId, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await NextRollNoAsync(db, sessionId, sectionId, ct);
    }

    internal static async Task<string> NextRollNoAsync(IAppDbContext db, Guid sessionId, Guid sectionId, CancellationToken ct)
    {
        var rolls = await db.Enrollments.Where(e => e.SessionId == sessionId && e.SectionId == sectionId && e.RollNo != null)
            .Select(e => e.RollNo!).ToListAsync(ct);
        var max = rolls.Select(r => int.TryParse(r, out var n) ? n : 0).DefaultIfEmpty(0).Max();
        return (max + 1).ToString();
    }

    public async Task EnsureCapacityForAsync(IAppDbContext db, int newStudents, CancellationToken ct)
    {
        var active = await db.Students.CountAsync(s => s.Status == StudentStatus.Active, ct);
        if (active + newStudents > license.MaxStudents)
            throw new BusinessRuleException($"Your licence allows {license.MaxStudents:N0} active students (currently {active:N0}). Contact your vendor to upgrade.");
    }

    public async Task<Guid> AdmitAsync(AdmissionModel model, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.Admit);
        await admissionValidator.ValidateAndThrowAsync(model, ct);
        await using var db = dbFactory.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await EnsureCapacityForAsync(db, 1, ct);

        if (!await db.Sections.AnyAsync(s => s.Id == model.SectionId, ct)) throw new NotFoundException("Section");
        var student = await CreateStudentAsync(db, model, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return student.Id;
    }

    /// <summary>Creates student + (new or existing) family/guardian + enrollment. Caller saves.</summary>
    internal async Task<Student> CreateStudentAsync(IAppDbContext db, AdmissionModel model, CancellationToken ct)
    {
        var (family, guardian) = await ResolveFamilyAsync(db, model.ExistingFamilyId, model.Guardian, ct);

        var admissionNo = model.Student.AdmissionNo.Clean()?.ToUpperInvariant();
        if (admissionNo is null)
        {
            var prefix = await db.Schools.Select(s => s.AdmissionNoPrefix).FirstAsync(ct);
            do { admissionNo = $"{prefix}{await sequences.NextAsync(db, SequenceKeys.Admission, ct):0000}"; }
            while (await db.Students.AnyAsync(s => s.AdmissionNo == admissionNo, ct));
        }
        else if (await db.Students.AnyAsync(s => s.AdmissionNo == admissionNo, ct))
        {
            throw new BusinessRuleException($"Admission no. {admissionNo} is already used.");
        }

        var rollNo = model.RollNo.Clean() ?? await NextRollNoAsync(db, model.SessionId, model.SectionId, ct);
        if (await db.Enrollments.AnyAsync(e => e.SessionId == model.SessionId && e.SectionId == model.SectionId && e.RollNo == rollNo, ct))
            throw new BusinessRuleException($"Roll no. {rollNo} is already taken in this section.");

        var student = new Student
        {
            AdmissionNo = admissionNo,
            Family = family,
            FamilyId = family.Id,
            Guardian = guardian,
            GuardianId = guardian.Id,
        };
        Apply(student, model.Student);
        student.Address ??= guardian.Address;
        student.Enrollments.Add(new Enrollment { SessionId = model.SessionId, SectionId = model.SectionId, RollNo = rollNo });
        db.Students.Add(student);
        return student;
    }

    private async Task<(Family, Guardian)> ResolveFamilyAsync(IAppDbContext db, Guid? existingFamilyId, GuardianModel g, CancellationToken ct)
    {
        if (existingFamilyId is { } fid)
        {
            var family = await db.Families.Include(f => f.Guardians).FirstOrDefaultAsync(f => f.Id == fid, ct) ?? throw new NotFoundException("Family");
            var cnic = Validation.NormaliseCnic(g.Cnic);
            var mobile = Validation.NormaliseMobile(g.Mobile);
            var guardian = family.Guardians.FirstOrDefault(x => (cnic != null && x.Cnic == cnic) || x.Mobile == mobile)
                           ?? family.Guardians.OrderBy(x => x.CreatedAt).First();
            Apply(guardian, g);
            return (family, guardian);
        }

        var newFamily = new Family { Code = $"FAM-{await sequences.NextAsync(db, SequenceKeys.Family, ct):0000}" };
        var newGuardian = new Guardian { FamilyId = newFamily.Id };
        Apply(newGuardian, g);
        newFamily.Guardians.Add(newGuardian);
        db.Families.Add(newFamily);
        return (newFamily, newGuardian);
    }

    // ---------------------------------------------------------------- edits

    public async Task UpdateStudentAsync(StudentEditModel model, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.Edit);
        await studentValidator.ValidateAndThrowAsync(model, ct);
        await using var db = dbFactory.Create();
        var s = await db.Students.FirstOrDefaultAsync(x => x.Id == model.Id, ct) ?? throw new NotFoundException("Student");
        var no = model.AdmissionNo.Clean()?.ToUpperInvariant() ?? s.AdmissionNo;
        if (no != s.AdmissionNo && await db.Students.AnyAsync(x => x.AdmissionNo == no && x.Id != s.Id, ct))
            throw new BusinessRuleException($"Admission no. {no} is already used.");
        s.AdmissionNo = no;
        Apply(s, model);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Updates the guardian. Shared by all siblings of the family.</summary>
    public async Task UpdateGuardianAsync(GuardianModel model, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.Edit);
        await guardianValidator.ValidateAndThrowAsync(model, ct);
        await using var db = dbFactory.Create();
        var g = await db.Guardians.FirstOrDefaultAsync(x => x.Id == model.Id, ct) ?? throw new NotFoundException("Guardian");
        Apply(g, model);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Moves a student to another section in the same session (or enrolls them if not enrolled).</summary>
    public async Task ChangeSectionAsync(Guid studentId, Guid sessionId, Guid sectionId, string? rollNo, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.Edit);
        await using var db = dbFactory.Create();
        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == studentId, ct) ?? throw new NotFoundException("Student");
        if (student.Status != StudentStatus.Active) throw new BusinessRuleException("Only active students can be moved.");
        var roll = rollNo.Clean() ?? await NextRollNoAsync(db, sessionId, sectionId, ct);
        if (await db.Enrollments.AnyAsync(e => e.SessionId == sessionId && e.SectionId == sectionId && e.RollNo == roll && e.StudentId != studentId, ct))
            throw new BusinessRuleException($"Roll no. {roll} is already taken in this section.");
        var enrollment = await db.Enrollments.FirstOrDefaultAsync(e => e.StudentId == studentId && e.SessionId == sessionId, ct);
        if (enrollment is null)
        {
            db.Enrollments.Add(new Enrollment { StudentId = studentId, SessionId = sessionId, SectionId = sectionId, RollNo = roll });
        }
        else
        {
            enrollment.SectionId = sectionId;
            enrollment.RollNo = roll;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<string> SetPhotoAsync(Guid studentId, Stream content, string fileName, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.Edit);
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext is not (".jpg" or ".jpeg" or ".png")) throw new BusinessRuleException("The photo must be a JPG or PNG image.");
        var relative = $"students/{studentId:N}-{Environment.TickCount64}{ext}";
        var full = paths.ResolveUpload(relative)!;
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await using (var file = File.Create(full)) await content.CopyToAsync(file, ct);
        if (new FileInfo(full).Length > MaxPhotoBytes) { File.Delete(full); throw new BusinessRuleException("The photo must be smaller than 2 MB."); }

        await using var db = dbFactory.Create();
        var s = await db.Students.FirstOrDefaultAsync(x => x.Id == studentId, ct) ?? throw new NotFoundException("Student");
        var old = s.PhotoPath;
        s.PhotoPath = relative;
        await db.SaveChangesAsync(ct);
        if (paths.ResolveUpload(old) is { } oldFile && File.Exists(oldFile)) File.Delete(oldFile);
        return relative;
    }

    /// <summary>For the photo endpoint: returns the file path if the current user may see the student.</summary>
    public async Task<string?> GetPhotoFileAsync(Guid studentId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.View);
        await scope.EnsureStudentAsync(studentId, ct);
        await using var db = dbFactory.Create();
        var path = await db.Students.AsNoTracking().Where(s => s.Id == studentId).Select(s => s.PhotoPath).FirstOrDefaultAsync(ct);
        return paths.ResolveUpload(path);
    }

    // ---------------------------------------------------------------- mapping

    private static GuardianModel ToModel(Guardian g) => new()
    {
        Id = g.Id, Name = g.Name, Relation = g.Relation, Cnic = g.Cnic, Mobile = g.Mobile, WhatsApp = g.WhatsApp,
        Occupation = g.Occupation, Address = g.Address,
    };

    private static void Apply(Student s, StudentEditModel m)
    {
        s.AdmissionDate = m.AdmissionDate;
        s.FullName = m.FullName.Trim();
        s.FatherName = m.FatherName.Trim();
        s.Gender = m.Gender;
        s.DateOfBirth = m.DateOfBirth;
        s.BFormNo = Validation.NormaliseCnic(m.BFormNo);
        s.Religion = m.Religion.Clean();
        s.Address = m.Address.Clean();
        s.PreviousSchool = m.PreviousSchool.Clean();
        s.BloodGroup = m.BloodGroup.Clean();
    }

    private static void Apply(Guardian g, GuardianModel m)
    {
        g.Name = m.Name.Trim();
        g.Relation = m.Relation.Trim();
        g.Cnic = Validation.NormaliseCnic(m.Cnic);
        g.Mobile = Validation.NormaliseMobile(m.Mobile);
        g.WhatsApp = Validation.NormaliseMobile(m.WhatsApp);
        g.Occupation = m.Occupation.Clean();
        g.Address = m.Address.Clean();
    }
}
