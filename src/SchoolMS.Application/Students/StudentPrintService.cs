using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Academics;
using SchoolMS.Application.Common;
using SchoolMS.Application.Printing;

namespace SchoolMS.Application.Students;

/// <summary>Builds printable student documents (SLC, admission form, ID cards).</summary>
public sealed class StudentPrintService(
    IAppDbContextFactory dbFactory,
    ICurrentSchool school,
    StoragePaths paths,
    IPdfRenderer pdf,
    IClock clock,
    AccessScope scope)
{
    public async Task<byte[]> SchoolLeavingCertificateAsync(Guid studentId, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var s = await db.Students.AsNoTracking().FirstOrDefaultAsync(x => x.Id == studentId, ct) ?? throw new NotFoundException("Student");
        var w = await db.Withdrawals.AsNoTracking().Where(x => x.StudentId == studentId).OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct)
                ?? throw new BusinessRuleException("This student has not been withdrawn.");
        var admissionClass = await db.Enrollments.AsNoTracking().Where(e => e.StudentId == studentId)
            .OrderBy(e => e.Session!.StartDate).Select(e => e.Section!.Class!.Name).FirstOrDefaultAsync(ct);

        return pdf.SchoolLeavingCertificate(new SlcData(
            PrintHelpers.Header(school, paths), w.SlcNo, s.AdmissionNo, s.FullName, s.FatherName, s.Gender.ToString(),
            s.DateOfBirth, s.BFormNo, s.AdmissionDate, admissionClass, w.WithdrawalDate, w.LastClass, w.Reason, w.Conduct,
            w.Remarks, w.OutstandingDues <= 0, clock.Today));
    }

    public async Task<byte[]> AdmissionFormAsync(Guid studentId, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var s = await db.Students.AsNoTracking().Include(x => x.Guardian).Include(x => x.Family)
            .FirstOrDefaultAsync(x => x.Id == studentId, ct) ?? throw new NotFoundException("Student");
        var e = await db.Enrollments.AsNoTracking().Where(x => x.StudentId == studentId)
            .OrderByDescending(x => x.Session!.IsActive).ThenByDescending(x => x.Session!.StartDate)
            .Select(x => new { x.SessionId, x.SectionId, Session = x.Session!.Name, Label = x.Section!.Class!.Name + " - " + x.Section.Name, x.RollNo })
            .FirstOrDefaultAsync(ct);
        if (e is not null) await scope.EnsureSectionAsync(e.SessionId, e.SectionId, ct);
        var g = s.Guardian!;
        return pdf.AdmissionForm(new AdmissionFormData(
            PrintHelpers.Header(school, paths), s.AdmissionNo, s.AdmissionDate, s.FullName, s.FatherName, s.Gender.ToString(),
            s.DateOfBirth, s.BFormNo, s.Religion, s.BloodGroup, s.Address, s.PreviousSchool, e?.Label, e?.RollNo, e?.Session ?? "",
            s.Family!.Code, g.Name, g.Relation, g.Cnic, g.Mobile, g.WhatsApp, g.Occupation,
            PrintHelpers.ReadUpload(paths, s.PhotoPath)));
    }

    /// <summary>ID cards for given students, or for a whole section of the active session.</summary>
    public async Task<byte[]> IdCardsAsync(IReadOnlyCollection<Guid>? studentIds, Guid? sectionId, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var session = await db.AcademicSessions.AsNoTracking().FirstOrDefaultAsync(x => x.IsActive, ct)
                      ?? throw new BusinessRuleException("There is no active session.");
        if (sectionId is { } sid) await scope.EnsureSectionAsync(session.Id, sid, ct);

        var q = db.Enrollments.AsNoTracking().Where(x => x.SessionId == session.Id && x.Student!.Status == Domain.Students.StudentStatus.Active);
        if (studentIds is { Count: > 0 }) q = q.Where(x => studentIds.Contains(x.StudentId));
        else if (sectionId is { } sec) q = q.Where(x => x.SectionId == sec);
        else throw new BusinessRuleException("Choose students or a section.");

        var rows = await q.OrderBy(x => x.Section!.Class!.DisplayOrder).ThenBy(x => x.Section!.Name).ThenBy(x => x.Student!.FullName)
            .Select(x => new
            {
                x.Student!.AdmissionNo, x.Student.FullName, x.Student.FatherName, Label = x.Section!.Class!.Name + " - " + x.Section.Name,
                x.RollNo, x.Student.Guardian!.Mobile, x.Student.BloodGroup, x.Student.DateOfBirth, x.Student.PhotoPath,
            }).ToListAsync(ct);
        if (rows.Count == 0) throw new BusinessRuleException("No students found.");

        var cards = rows.Select(r => new IdCardData(r.AdmissionNo, r.FullName, r.FatherName, r.Label, r.RollNo, r.Mobile, r.BloodGroup,
            r.DateOfBirth, PrintHelpers.ReadUpload(paths, r.PhotoPath))).ToList();
        return pdf.IdCards(new IdCardsData(PrintHelpers.Header(school, paths), session.Name, session.EndDate, cards));
    }
}
