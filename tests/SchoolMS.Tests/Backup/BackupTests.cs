using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SchoolMS.Application;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Backup;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Schools;
using SchoolMS.Infrastructure;
using SchoolMS.Tests.TestSupport;

namespace SchoolMS.Tests.Backup;

public class BackupTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("schoolms-bak-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private (IServiceProvider Services, StoragePaths Paths, FakeCurrentUser User) Build()
    {
        var paths = new StoragePaths(_root);
        paths.EnsureCreated();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = database.ConnectionString })
            .Build();
        var user = new FakeCurrentUser();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddApplication();
        services.AddInfrastructure(config, paths, devUnlimitedLicense: true);
        services.AddSingleton<ICurrentUser>(user);
        return (services.BuildServiceProvider(), paths, user);
    }

    [Fact]
    public void Backups_are_overdue_after_two_days()
    {
        var now = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
        BackupService.IsOverdue(null, now).Should().BeTrue();
        BackupService.IsOverdue(now.AddDays(-2), now).Should().BeFalse();
        BackupService.IsOverdue(now.AddDays(-2).AddMinutes(-1), now).Should().BeTrue();
    }

    [Fact]
    public async Task Backup_and_restore_bring_back_the_data()
    {
        var (sp, paths, user) = Build();
        var schoolId = await database.CreateSchoolAsync("Before Backup");
        await using var scope = sp.CreateAsyncScope();
        var backups = scope.ServiceProvider.GetRequiredService<BackupService>();
        var engine = sp.GetRequiredService<IBackupEngine>();

        var file = await backups.BackupNowAsync();
        file.Name.Should().MatchRegex(@"^schoolms-\d{8}-\d{6}-manual\.dump$");
        file.SizeBytes.Should().BeGreaterThan(0);
        (await BackupService.IsPgDumpAsync(Path.Combine(paths.Backups, file.Name))).Should().BeTrue();
        engine.LastSuccessUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));

        // Change the data after the backup.
        await using (var db = database.CreateContext(schoolId))
        {
            (await db.Schools.SingleAsync()).Name = "Changed Later";
            await db.SaveChangesAsync();
        }

        await backups.RestoreAsync(file.Name);
        await using (var db = database.CreateContext(schoolId))
            (await db.Schools.SingleAsync()).Name.Should().Be("Before Backup");

        engine.List().Should().Contain(f => f.Kind == BackupKind.BeforeRestore, "a safety backup is taken before restoring");
        user.AllPermissions.Should().BeTrue();
    }

    [Fact]
    public async Task A_bad_file_is_refused_and_the_data_is_untouched()
    {
        var (sp, _, _) = Build();
        var schoolId = await database.CreateSchoolAsync("Keep Me");
        await using var scope = sp.CreateAsyncScope();
        var backups = scope.ServiceProvider.GetRequiredService<BackupService>();

        await backups.Invoking(b => b.RestoreUploadAsync(new MemoryStream("not a dump"u8.ToArray())))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*not a SchoolMS backup*");
        // Looks like a dump but is not one: pg_restore fails and the live database is left as it was.
        await backups.Invoking(b => b.RestoreUploadAsync(new MemoryStream("PGDMP garbage"u8.ToArray())))
            .Should().ThrowAsync<InvalidOperationException>();
        await using var db = database.CreateContext(schoolId);
        (await db.Schools.SingleAsync()).Name.Should().Be("Keep Me");
    }

    [Fact]
    public async Task Only_admins_with_the_backup_permission_may_back_up_or_restore()
    {
        var (sp, _, user) = Build();
        user.AllPermissions = false;
        await using var scope = sp.CreateAsyncScope();
        var backups = scope.ServiceProvider.GetRequiredService<BackupService>();
        FluentActions.Invoking(() => backups.Status()).Should().Throw<ForbiddenException>();
        await backups.Invoking(b => b.BackupNowAsync()).Should().ThrowAsync<ForbiddenException>();
        await backups.Invoking(b => b.RestoreAsync("x.dump")).Should().ThrowAsync<ForbiddenException>();
        user.Permissions.Add(Permissions.Admin.Backup);
        backups.Status().Files.Should().BeEmpty();
        backups.DownloadPath("../secret.txt").Should().BeNull("only backup file names are served");
    }

    [Fact]
    public async Task Settings_are_validated_and_a_second_copy_is_written()
    {
        var (sp, paths, _) = Build();
        await database.CreateSchoolAsync();
        await using var scope = sp.CreateAsyncScope();
        var backups = scope.ServiceProvider.GetRequiredService<BackupService>();
        await backups.Invoking(b => b.SaveSettingsAsync(new BackupSettings("relative\\path"))).Should().ThrowAsync<BusinessRuleException>();
        await backups.Invoking(b => b.SaveSettingsAsync(new BackupSettings(null, 1))).Should().ThrowAsync<BusinessRuleException>();

        var second = Path.Combine(_root, "usb");
        await backups.SaveSettingsAsync(new BackupSettings(second, 3));
        for (var i = 0; i < 4; i++)
        {
            await backups.BackupNowAsync();
            await Task.Delay(1100); // file names are per second
        }
        Directory.GetFiles(paths.Backups, "*.dump").Should().HaveCount(3, "only the newest 3 are kept");
        Directory.GetFiles(second, "*.dump").Should().HaveCount(3);
    }
}
