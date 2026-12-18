namespace SchoolMS.Application.Students;

/// <summary>Outstanding fee balance for a student (implemented by the Fees module).</summary>
public interface IStudentBalanceProvider
{
    Task<decimal> GetOutstandingAsync(Guid studentId, CancellationToken ct = default);
}

/// <summary>Pass/fail suggestion for the promotion wizard (implemented by the Exams module).</summary>
public interface IPromotionResultProvider
{
    /// <summary>Returns studentId → passed? for students with a final result in the session.</summary>
    Task<IReadOnlyDictionary<Guid, bool>> GetResultsAsync(Guid sessionId, Guid sectionId, CancellationToken ct = default);
}

internal sealed class NoBalanceProvider : IStudentBalanceProvider
{
    public Task<decimal> GetOutstandingAsync(Guid studentId, CancellationToken ct = default) => Task.FromResult(0m);
}

internal sealed class NoResultProvider : IPromotionResultProvider
{
    public Task<IReadOnlyDictionary<Guid, bool>> GetResultsAsync(Guid sessionId, Guid sectionId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, bool>>(new Dictionary<Guid, bool>());
}
