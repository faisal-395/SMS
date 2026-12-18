using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Students;

public sealed class StudentDocumentService(IAppDbContextFactory dbFactory, ICurrentUser user, StoragePaths paths, Academics.AccessScope scope)
{
    public const long MaxBytes = 10 * 1024 * 1024;
    private static readonly string[] Allowed = [".pdf", ".jpg", ".jpeg", ".png", ".doc", ".docx"];

    public async Task<IReadOnlyList<DocumentRow>> ListAsync(Guid studentId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.View);
        await scope.EnsureStudentAsync(studentId, ct);
        await using var db = dbFactory.Create();
        return await db.StudentDocuments.AsNoTracking().Where(d => d.StudentId == studentId).OrderByDescending(d => d.CreatedAt)
            .Select(d => new DocumentRow(d.Id, d.Title, d.FileName, d.ContentType, d.SizeBytes, d.CreatedAt)).ToListAsync(ct);
    }

    public async Task UploadAsync(Guid studentId, string title, Stream content, string fileName, string contentType, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.Edit);
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!Allowed.Contains(ext)) throw new BusinessRuleException("Allowed files: PDF, JPG, PNG, Word.");
        var relative = $"documents/{studentId:N}/{Guid.CreateVersion7():N}{ext}";
        var full = paths.ResolveUpload(relative)!;
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        long size;
        await using (var file = File.Create(full))
        {
            await content.CopyToAsync(file, ct);
            size = file.Length;
        }
        if (size > MaxBytes) { File.Delete(full); throw new BusinessRuleException("Files must be smaller than 10 MB."); }

        await using var db = dbFactory.Create();
        db.StudentDocuments.Add(new StudentDocument
        {
            StudentId = studentId,
            Title = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(fileName) : title.Trim(),
            FileName = Path.GetFileName(fileName),
            StoredPath = relative,
            ContentType = contentType,
            SizeBytes = size,
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid documentId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.Edit);
        await using var db = dbFactory.Create();
        var doc = await db.StudentDocuments.FirstOrDefaultAsync(d => d.Id == documentId, ct) ?? throw new NotFoundException("Document");
        db.StudentDocuments.Remove(doc);
        await db.SaveChangesAsync(ct);
    }

    public async Task<(string Path, string FileName, string ContentType)?> GetFileAsync(Guid documentId, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        user.Demand(Permissions.Students.View);
        var doc = await db.StudentDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == documentId, ct);
        if (doc is not null) await scope.EnsureStudentAsync(doc.StudentId, ct);
        var full = paths.ResolveUpload(doc?.StoredPath);
        return doc is null || full is null || !File.Exists(full) ? null : (full, doc.FileName, doc.ContentType);
    }
}
