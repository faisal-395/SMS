using Microsoft.EntityFrameworkCore;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Abstractions;

public partial interface IAppDbContext
{
    DbSet<Family> Families { get; }
    DbSet<Guardian> Guardians { get; }
    DbSet<Student> Students { get; }
    DbSet<Enrollment> Enrollments { get; }
    DbSet<StudentDocument> StudentDocuments { get; }
    DbSet<Withdrawal> Withdrawals { get; }
}

/// <summary>Gap-tolerant per-school counters (runs inside the caller's transaction).</summary>
public interface ISequenceGenerator
{
    Task<long> NextAsync(IAppDbContext db, string key, CancellationToken ct = default);
}

public static class SequenceKeys
{
    public const string Admission = "admission";
    public const string Family = "family";
    public const string Slc = "slc";
    public static string Voucher(int yymm) => $"voucher-{yymm}";
    public const string Receipt = "receipt";
}
