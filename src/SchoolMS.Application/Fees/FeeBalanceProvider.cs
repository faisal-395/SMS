using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Students;

namespace SchoolMS.Application.Fees;

/// <summary>Outstanding fees for withdrawal checks and the student profile.</summary>
public sealed class FeeBalanceProvider(IAppDbContextFactory dbFactory) : IStudentBalanceProvider
{
    public async Task<decimal> GetOutstandingAsync(Guid studentId, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return (await FeeQueries.LinesAsync(db, [studentId], ct)).Sum(l => l.Balance);
    }
}
