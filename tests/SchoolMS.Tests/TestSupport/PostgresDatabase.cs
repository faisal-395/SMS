using Microsoft.EntityFrameworkCore;
using Npgsql;
using SchoolMS.Application.Abstractions;
using SchoolMS.Domain.Schools;
using SchoolMS.Infrastructure;
using SchoolMS.Infrastructure.Persistence;

namespace SchoolMS.Tests.TestSupport;

/// <summary>
/// A throw-away PostgreSQL database per test class, migrated to the latest schema.
/// Uses SCHOOLMS_TEST_DB (a server connection string) or the local dev server.
/// </summary>
public sealed class PostgresDatabase : IAsyncLifetime
{
    private static readonly string Server =
        Environment.GetEnvironmentVariable("SCHOOLMS_TEST_DB") ?? "Host=localhost;Username=postgres;Password=postgres";

    private readonly string _name = "schoolms_test_" + Guid.NewGuid().ToString("N")[..12];

    public string ConnectionString => new NpgsqlConnectionStringBuilder(Server) { Database = _name }.ConnectionString;
    public DbContextOptions<AppDbContext> Options { get; private set; } = default!;

    public async Task InitializeAsync()
    {
        var builder = new DbContextOptionsBuilder<AppDbContext>();
        DependencyInjection.ConfigureDb(builder, ConnectionString);
        Options = builder.Options;
        await using var db = CreateContext(Guid.Empty);
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var conn = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(Server) { Database = "postgres" }.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS {_name} WITH (FORCE)", conn);
        await cmd.ExecuteNonQueryAsync();
    }

    public AppDbContext CreateContext(Guid schoolId, ICurrentUser? user = null, FakeLicense? license = null, IClock? clock = null) =>
        new(Options, new FakeCurrentSchool(schoolId), user ?? new FakeCurrentUser(), license ?? new FakeLicense(), clock ?? new SystemClock());

    public TestFactory CreateFactory(Guid schoolId, FakeCurrentUser? user = null, FakeLicense? license = null, IClock? clock = null) =>
        new(this, schoolId, user ?? new FakeCurrentUser(), license ?? new FakeLicense(), clock ?? new SystemClock());

    /// <summary>Creates a school row and returns its id.</summary>
    public async Task<Guid> CreateSchoolAsync(string name = "Test School")
    {
        var school = new School { Name = name };
        school.SchoolId = school.Id;
        await using var db = CreateContext(school.Id);
        db.Schools.Add(school);
        await db.SaveChangesAsync();
        return school.Id;
    }
}

public sealed class TestFactory(PostgresDatabase db, Guid schoolId, FakeCurrentUser user, FakeLicense license, IClock clock) : IAppDbContextFactory
{
    public Guid SchoolId => schoolId;
    public FakeCurrentUser User => user;
    public FakeLicense License => license;
    public IClock Clock => clock;
    public FakeCurrentSchool CurrentSchool { get; } = new(schoolId);
    public IAppDbContext Create() => db.CreateContext(schoolId, user, license, clock);
    public AppDbContext CreateDb() => db.CreateContext(schoolId, user, license, clock);
}
