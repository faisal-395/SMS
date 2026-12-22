using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SchoolMS.Application.Abstractions;
using SchoolMS.Infrastructure.Identity;
using SchoolMS.Infrastructure.Licensing;
using SchoolMS.Infrastructure.Persistence;
using SchoolMS.Infrastructure.Services;
using SchoolMS.Licensing;

namespace SchoolMS.Infrastructure;

public static class DependencyInjection
{
    public const string DefaultConnection = "Host=localhost;Database=schoolms_dev;Username=postgres;Password=postgres";

    public static void ConfigureDb(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npg => npg.MigrationsHistoryTable("__ef_migrations_history"))
               .UseSnakeCaseNamingConvention();

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, StoragePaths paths, bool devUnlimitedLicense = false)
    {
        var cs = configuration.GetConnectionString("Default") ?? DefaultConnection;

        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        ConfigureDb(optionsBuilder, cs);
        services.AddSingleton(optionsBuilder.Options);

        services.AddSingleton(paths);
        services.AddSingleton<ICurrentSchool, SingleSchoolProvider>();
        if (devUnlimitedLicense)
        {
            // Licensing:DevModules (e.g. "attendance,exams" or a package name such as "Basic") previews a smaller licence.
            services.AddSingleton(_ => new UnlimitedLicenseService(configuration["Licensing:DevModules"]));
            services.AddSingleton<ILicenseService>(sp => sp.GetRequiredService<UnlimitedLicenseService>());
            services.AddSingleton<ILicenseActivation>(sp => sp.GetRequiredService<UnlimitedLicenseService>());
        }
        else
        {
            services.AddSingleton<FileLicenseService>();
            services.AddSingleton<ILicenseService>(sp => sp.GetRequiredService<FileLicenseService>());
            services.AddSingleton<ILicenseActivation>(sp => sp.GetRequiredService<FileLicenseService>());
            services.AddHostedService<LicenseMonitor>();
        }

        services.AddScoped<AppDbContextFactory>();
        services.AddScoped<IAppDbContextFactory>(sp => sp.GetRequiredService<AppDbContextFactory>());
        services.AddScoped<IDbContextFactory<AppDbContext>>(sp => sp.GetRequiredService<AppDbContextFactory>());
        // Only ASP.NET Core Identity resolves AppDbContext directly; everything else uses the factory.
        services.AddScoped(sp => sp.GetRequiredService<AppDbContextFactory>().CreateDbContext());

        services.AddIdentityCore<ApplicationUser>(o =>
            {
                o.Password.RequiredLength = 8;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                o.User.RequireUniqueEmail = false;
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        services.AddScoped<IIdentityService, IdentityService>();
        services.AddSingleton<ISequenceGenerator, SequenceGenerator>();
        services.AddSingleton<IExcelService, Excel.ExcelService>();
        services.AddSingleton<Application.Printing.IPdfRenderer, Pdf.PdfRenderer>();

        // SMS: gateways are picked by the provider chosen in SMS settings; the worker drains the outbox.
        services.AddHttpClient(Sms.HttpSmsGateway.ClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddTransient<Application.Messaging.ISmsGateway, Sms.NullSmsGateway>();
        services.AddTransient<Application.Messaging.ISmsGateway, Sms.HttpSmsGateway>();
        services.AddHostedService<Sms.SmsOutboxWorker>();

        services.AddSingleton<IBackupEngine, Backup.PgBackupEngine>();
        if (configuration.GetValue("Backup:Daily", true)) services.AddHostedService<Backup.BackupWorker>();
        return services;
    }

    /// <summary>Applies pending migrations, ensures roles, and loads the school. Call once at startup.</summary>
    public static async Task InitialiseDatabaseAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        await using (var db = scope.ServiceProvider.GetRequiredService<AppDbContextFactory>().CreateDbContext())
        {
            await db.Database.MigrateAsync(ct);
        }
        await scope.ServiceProvider.GetRequiredService<IIdentityService>().EnsureRolesAsync(ct);
        await services.GetRequiredService<ICurrentSchool>().RefreshAsync(ct);
        await services.GetRequiredService<ILicenseService>().RefreshAsync(ct);
    }
}
