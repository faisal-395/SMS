using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Schools;
using SchoolMS.Infrastructure.Persistence;

namespace SchoolMS.Infrastructure.Seeding;

/// <summary>
/// Development-only sample data. Runs when the database has no school yet, so the first-run
/// wizard is skipped in development. Log in as admin / admin123 (other users: see below).
/// </summary>
public static partial class DevSeeder
{
    public const string DevPassword = "admin123";

    public static async Task SeedDevelopmentDataAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DevSeeder");
        var factory = sp.GetRequiredService<AppDbContextFactory>();
        var identity = sp.GetRequiredService<IIdentityService>();

        await using (var check = factory.CreateDbContext())
        {
            if (await check.Schools.IgnoreQueryFilters().AnyAsync(ct)) return;
        }

        logger.LogInformation("Seeding development data…");
        var school = new School
        {
            Name = "Al-Noor Model School",
            Address = "Street 12, Gulberg III, Lahore",
            Phone = "042-35761234",
            Email = "info@alnoor.edu.pk",
            PrincipalName = "Mrs. Shazia Malik",
            RegistrationNo = "PEIRA-LHR-2019-0456",
            AdmissionNoPrefix = "ANS-",
        };
        school.SchoolId = school.Id;
        await using (var db = factory.CreateDbContext())
        {
            db.Schools.Add(school);
            await db.SaveChangesAsync(ct);
        }
        await sp.GetRequiredService<ICurrentSchool>().RefreshAsync(ct);

        await identity.EnsureRolesAsync(ct);
        await identity.CreateUserAsync(school.Id, "admin", "School Admin", null, DevPassword, [Roles.Admin], null, ct);
        await identity.CreateUserAsync(school.Id, "principal", "Shazia Malik", null, DevPassword, [Roles.Principal], null, ct);
        await identity.CreateUserAsync(school.Id, "accountant", "Imran Qureshi", null, DevPassword, [Roles.Accountant], null, ct);

        await SeedModulesAsync(sp, school, ct);
        logger.LogInformation("Development data seeded. Log in as admin / {Password}", DevPassword);
    }

    /// <summary>Extended by later phases (classes, students, fees…).</summary>
    static partial void SeedModules(IServiceProvider sp, School school, List<Func<CancellationToken, Task>> steps);

    private static async Task SeedModulesAsync(IServiceProvider sp, School school, CancellationToken ct)
    {
        var steps = new List<Func<CancellationToken, Task>>();
        SeedModules(sp, school, steps);
        foreach (var step in steps) await step(ct);
    }
}
