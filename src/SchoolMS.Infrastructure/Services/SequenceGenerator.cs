using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SchoolMS.Application.Abstractions;

namespace SchoolMS.Infrastructure.Services;

/// <summary>Atomic "get next number" using an upsert on number_sequences.</summary>
public sealed class SequenceGenerator(ICurrentSchool school) : ISequenceGenerator
{
    public async Task<long> NextAsync(IAppDbContext db, string key, CancellationToken ct = default)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await db.Database.OpenConnectionAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        cmd.CommandText = """
            INSERT INTO number_sequences (school_id, key, next_value) VALUES (@school, @key, 2)
            ON CONFLICT (school_id, key) DO UPDATE SET next_value = number_sequences.next_value + 1
            RETURNING next_value - 1
            """;
        var p1 = cmd.CreateParameter(); p1.ParameterName = "school"; p1.Value = school.SchoolId; cmd.Parameters.Add(p1);
        var p2 = cmd.CreateParameter(); p2.ParameterName = "key"; p2.Value = key; cmd.Parameters.Add(p2);
        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt64(result);
    }
}
