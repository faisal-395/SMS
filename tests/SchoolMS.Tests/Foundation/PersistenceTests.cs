using Microsoft.EntityFrameworkCore;
using SchoolMS.Domain.Auditing;
using SchoolMS.Domain.Schools;
using SchoolMS.Licensing;
using SchoolMS.Tests.TestSupport;

namespace SchoolMS.Tests.Foundation;

public class PersistenceTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task Schools_are_isolated_by_tenant_filter()
    {
        var a = await database.CreateSchoolAsync("A");
        var b = await database.CreateSchoolAsync("B");

        await using var dbA = database.CreateContext(a);
        (await dbA.Schools.Select(s => s.Name).ToListAsync()).Should().Equal("A");

        await using var dbB = database.CreateContext(b);
        (await dbB.Schools.Select(s => s.Name).ToListAsync()).Should().Equal("B");
    }

    [Fact]
    public async Task Audit_columns_are_stamped_and_deletes_are_soft()
    {
        var user = new FakeCurrentUser { UserName = "faisal" };
        var schoolId = await database.CreateSchoolAsync();
        await using (var db = database.CreateContext(schoolId, user))
        {
            var school = await db.Schools.SingleAsync();
            school.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
            school.Phone = "042-111";
            await db.SaveChangesAsync();
            school.UpdatedBy.Should().Be("faisal");

            db.Schools.Remove(school);
            await db.SaveChangesAsync();
        }

        await using (var db = database.CreateContext(schoolId, user))
        {
            (await db.Schools.AnyAsync()).Should().BeFalse("soft-deleted rows are hidden");
            var raw = await db.Schools.IgnoreQueryFilters([Infrastructure.Persistence.AppDbContext.SoftDeleteFilter]).SingleAsync();
            raw.IsDeleted.Should().BeTrue();
        }
    }

    [Fact]
    public async Task Read_only_licence_blocks_writes_but_allows_reads()
    {
        var schoolId = await database.CreateSchoolAsync();
        var license = new FakeLicense { Status = LicenseStatus.Expired };
        await using var db = database.CreateContext(schoolId, license: license);

        (await db.Schools.CountAsync()).Should().Be(1);
        var school = await db.Schools.SingleAsync();
        school.Name = "Changed";
        var act = () => db.SaveChangesAsync();
        await act.Should().ThrowAsync<LicenseReadOnlyException>();
    }

    [Fact]
    public async Task Audit_log_rows_are_always_writable()
    {
        var schoolId = await database.CreateSchoolAsync();
        await using var db = database.CreateContext(schoolId, license: new FakeLicense { Status = LicenseStatus.Invalid });
        db.AuditLogs.Add(new AuditLog { EntityName = "X", Action = "Test", Timestamp = DateTime.UtcNow });
        await db.SaveChangesAsync();
        (await db.AuditLogs.CountAsync()).Should().Be(1);
    }
}
