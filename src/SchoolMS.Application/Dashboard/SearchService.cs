using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Academics;
using SchoolMS.Application.Security;

namespace SchoolMS.Application.Dashboard;

/// <summary>The app-bar search: students by name or admission no, staff by name, vouchers and receipts by number.</summary>
public sealed class SearchService(IAppDbContextFactory dbFactory, ICurrentUser user, AccessScope scope)
{
    public async Task<IReadOnlyList<SearchHit>> SearchAsync(string? text, int take = 8, CancellationToken ct = default)
    {
        var q = text?.Trim();
        if (string.IsNullOrEmpty(q) || q.Length < 2) return [];
        var lower = q.ToLower();
        await using var db = dbFactory.Create();
        var hits = new List<SearchHit>();

        if (user.HasPermission(Permissions.Fees.View))
        {
            var vouchers = await db.FeeVouchers.AsNoTracking().Where(v => v.VoucherNo.ToLower().StartsWith(lower)).OrderByDescending(v => v.Month).Take(3)
                .Select(v => new { v.VoucherNo, v.StudentId, v.Month, v.Student!.FullName, v.Status }).ToListAsync(ct);
            hits.AddRange(vouchers.Select(v => new SearchHit(SearchKind.Voucher, $"Voucher {v.VoucherNo}", $"{v.FullName} · {v.Month:MMM yyyy} · {v.Status}", $"/fees/collect?student={v.StudentId}")));
            var receipts = await db.Payments.AsNoTracking().Where(p => p.ReceiptNo.ToLower().StartsWith(lower)).OrderByDescending(p => p.Date).Take(3)
                .Select(p => new { p.Id, p.ReceiptNo, p.Student!.FullName, p.Amount, p.Date }).ToListAsync(ct);
            hits.AddRange(receipts.Select(p => new SearchHit(SearchKind.Receipt, $"Receipt {p.ReceiptNo}", $"{p.FullName} · {Common.Money.Format(p.Amount)} · {p.Date:dd MMM yyyy}", $"/fees/receipts/{p.Id}.pdf")));
        }

        if (user.HasPermission(Permissions.Students.View))
        {
            var query = db.Students.AsNoTracking()
                .Where(s => s.FullName.ToLower().Contains(lower) || s.AdmissionNo.ToLower().Contains(lower) || s.FatherName.ToLower().Contains(lower));
            // Teachers find only students of their own sections in the current session.
            var sessionId = await db.AcademicSessions.Where(s => s.IsActive).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
            if (await scope.AllowedSectionIdsAsync(sessionId ?? Guid.Empty, ct) is { } allowed)
                query = query.Where(s => s.Enrollments.Any(e => e.SessionId == sessionId && allowed.Contains(e.SectionId)));
            var students = await query
                // Name matches first (starting with the text, then containing it), then admission no, then father's name.
                .OrderBy(s => s.FullName.ToLower().StartsWith(lower) ? 0 : s.FullName.ToLower().Contains(lower) ? 1 : s.AdmissionNo.ToLower().Contains(lower) ? 2 : 3)
                .ThenBy(s => s.Status).ThenBy(s => s.FullName).Take(take)
                .Select(s => new
                {
                    s.Id, s.FullName, s.FatherName, s.AdmissionNo, s.Status,
                    Label = s.Enrollments.OrderByDescending(e => e.Session!.StartDate).Select(e => e.Section!.Class!.Name + " - " + e.Section.Name).FirstOrDefault(),
                }).ToListAsync(ct);
            hits.AddRange(students.Select(s => new SearchHit(SearchKind.Student, s.FullName,
                $"{s.AdmissionNo} · {s.Label ?? "—"} · {(s.Status == Domain.Students.StudentStatus.Active ? $"c/o {s.FatherName}" : s.Status.ToString())}", $"/students/{s.Id}")));
        }

        if (user.HasPermission(Permissions.Staff.View))
        {
            var staff = await db.Staff.AsNoTracking().Where(s => s.FullName.ToLower().Contains(lower) || s.EmployeeNo.ToLower().Contains(lower))
                .OrderBy(s => s.FullName).Take(3).Select(s => new { s.Id, s.FullName, s.Designation, s.EmployeeNo }).ToListAsync(ct);
            hits.AddRange(staff.Select(s => new SearchHit(SearchKind.Staff, s.FullName, $"{s.Designation} · {s.EmployeeNo}", $"/staff/{s.Id}")));
        }
        return hits.Take(take + 4).ToList();
    }
}
