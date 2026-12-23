using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SchoolMS.Application.Abstractions;
using SchoolMS.Infrastructure.Licensing;
using SchoolMS.Infrastructure.Persistence;
using SchoolMS.Licensing;
using SchoolMS.Tests.TestSupport;

namespace SchoolMS.Tests.Licensing;

public sealed class MutableClock(DateTime utcNow) : IClock
{
    public DateTime UtcNow { get; set; } = utcNow;
    public DateOnly Today => DateOnly.FromDateTime(ToLocal(UtcNow));
    public DateTime ToLocal(DateTime utc) => utc.AddHours(5);
}

public class FileLicenseServiceTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("schoolms-lic-").FullName;
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public void Dispose()
    {
        _key.Dispose();
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private async Task<(FileLicenseService Service, MutableClock Clock, StoragePaths Paths)> CreateAsync()
    {
        var schoolId = await database.CreateSchoolAsync();
        var clock = new MutableClock(new DateTime(2026, 12, 18, 5, 0, 0, DateTimeKind.Utc));
        var paths = new StoragePaths(Path.Combine(_root, Guid.NewGuid().ToString("N")));
        paths.EnsureCreated();
        var services = new ServiceCollection();
        services.AddSingleton(paths);
        services.AddSingleton<IClock>(clock);
        services.AddSingleton<ICurrentSchool>(new FakeCurrentSchool(schoolId));
        services.AddScoped<ICurrentUser, FakeCurrentUser>();
        services.AddSingleton(database.Options);
        services.AddSingleton(new LicensePublicKey(_key.ExportSubjectPublicKeyInfoPem()));
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<FileLicenseService>();
        services.AddSingleton<ILicenseService>(sp => sp.GetRequiredService<FileLicenseService>());
        services.AddScoped<AppDbContextFactory>();
        var service = services.BuildServiceProvider().GetRequiredService<FileLicenseService>();
        return (service, clock, paths);
    }

    private string Licence(DateOnly expires) =>
        LicenseCodec.Write(LicenseRulesTests.Sign(LicenseRulesTests.Data(expires: expires), _key).Signed);

    [Fact]
    public async Task Without_a_licence_file_the_15_day_trial_runs_then_the_app_is_read_only()
    {
        var (service, clock, _) = await CreateAsync();
        ILicenseService license = service;
        await service.RefreshAsync();
        (service.Status, license.IsTrial, license.TrialEndsOn, license.IsReadOnly).Should().Be((LicenseStatus.Valid, true, new DateOnly(2027, 1, 1), false));
        service.MaxStudents.Should().Be(int.MaxValue, "no student limit in the trial");
        license.Modules.Should().BeEquivalentTo(LicenseModules.All, "every module can be tried");

        // The start date is stored: later checks count from it.
        clock.UtcNow = new DateTime(2026, 12, 30, 5, 0, 0, DateTimeKind.Utc);
        await service.RefreshAsync();
        (service.Status, license.TrialEndsOn).Should().Be((LicenseStatus.ExpiringSoon, new DateOnly(2027, 1, 1)));

        clock.UtcNow = new DateTime(2027, 1, 2, 5, 0, 0, DateTimeKind.Utc);
        await service.RefreshAsync();
        (service.Status, license.IsTrial, license.IsReadOnly).Should().Be((LicenseStatus.Expired, true, true));
        service.Message.Should().Contain("trial ended on 01 Jan 2027");
        license.Modules.Should().BeEquivalentTo(LicenseModules.All, "nothing is hidden while read-only");

        // A licence ends the trial.
        (await service.ActivateAsync(Licence(new(2027, 12, 31)))).Success.Should().BeTrue();
        (service.Status, license.IsTrial, license.TrialEndsOn, service.MaxStudents).Should().Be((LicenseStatus.Valid, false, null, 800));
    }

    [Fact]
    public async Task A_licence_works_on_any_computer()
    {
        var (first, _, _) = await CreateAsync();
        var (second, _, _) = await CreateAsync();
        var text = Licence(new(2027, 12, 31));
        (await first.ActivateAsync(text)).Success.Should().BeTrue();
        (await second.ActivateAsync(text)).Success.Should().BeTrue("licences are not tied to a computer");
    }

    [Fact]
    public async Task Activation_checks_and_saves_the_licence()
    {
        var (service, _, paths) = await CreateAsync();

        (await service.ActivateAsync("rubbish")).Should().Be(new ActivationResult(false, "This is not a SchoolMS licence file."));
        (await service.ActivateAsync(Licence(new(2026, 12, 1)))).Success.Should().BeFalse("it has already expired");
        File.Exists(paths.LicenseFile).Should().BeFalse();

        var result = await service.ActivateAsync(Licence(new(2027, 12, 31)));
        result.Should().Be(new ActivationResult(true, "Activated for Al-Noor Model School until 31 Dec 2027."));
        File.Exists(paths.LicenseFile).Should().BeTrue();
        (service.Status, service.MaxStudents, service.ExpiresOn, service.SchoolName).Should().Be((LicenseStatus.Valid, 800, new DateOnly(2027, 12, 31), "Al-Noor Model School"));
        ((ILicenseService)service).Modules.Should().BeEquivalentTo([LicenseModules.Sms], "the licence lists only SMS");
        ((ILicenseService)service).HasModule(LicenseModules.Exams).Should().BeFalse();
    }

    [Fact]
    public async Task Expiry_and_a_damaged_file_are_noticed_on_refresh()
    {
        var (service, clock, paths) = await CreateAsync();
        (await service.ActivateAsync(Licence(new(2027, 1, 10)))).Success.Should().BeTrue();
        service.Status.Should().Be(LicenseStatus.ExpiringSoon);

        clock.UtcNow = new DateTime(2027, 1, 11, 5, 0, 0, DateTimeKind.Utc);
        await service.RefreshAsync();
        service.Status.Should().Be(LicenseStatus.Expired);
        ((ILicenseService)service).IsReadOnly.Should().BeTrue();
        ((ILicenseService)service).Modules.Should().BeEquivalentTo([LicenseModules.Sms], "an expired licence keeps its own modules");

        await File.WriteAllTextAsync(paths.LicenseFile, (await File.ReadAllTextAsync(paths.LicenseFile)).Replace("\"maxStudents\": 800", "\"maxStudents\": 9000"));
        await service.RefreshAsync();
        (service.Status, service.Message).Should().Be((LicenseStatus.Invalid, "The licence file is not genuine or has been changed."));
    }

    [Fact]
    public async Task The_last_seen_date_is_kept_in_the_database_and_catches_a_clock_turned_back()
    {
        var (service, clock, _) = await CreateAsync();
        (await service.ActivateAsync(Licence(new(2027, 12, 31)))).Success.Should().BeTrue();
        clock.UtcNow = new DateTime(2027, 3, 1, 5, 0, 0, DateTimeKind.Utc);
        await service.RefreshAsync();
        service.Status.Should().Be(LicenseStatus.Valid);

        await using (var db = database.CreateContext(Guid.Empty))
            (await db.LicenseStates.IgnoreQueryFilters().Select(s => s.LastSeenOn).ToListAsync()).Should().Contain(new DateOnly(2027, 3, 1));

        // Back to January: refused, and the stored date does not move back.
        clock.UtcNow = new DateTime(2027, 1, 15, 5, 0, 0, DateTimeKind.Utc);
        await service.RefreshAsync();
        service.Status.Should().Be(LicenseStatus.Invalid);
        clock.UtcNow = new DateTime(2027, 3, 2, 5, 0, 0, DateTimeKind.Utc);
        await service.RefreshAsync();
        service.Status.Should().Be(LicenseStatus.Valid, "with the date corrected it works again");
    }
}
