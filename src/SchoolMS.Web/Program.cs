using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using MudBlazor;
using MudBlazor.Services;
using Serilog;
using SchoolMS.Application;
using SchoolMS.Application.Abstractions;
using SchoolMS.Infrastructure;
using SchoolMS.Infrastructure.Identity;
using SchoolMS.Infrastructure.Seeding;
using SchoolMS.Web.Components;
using SchoolMS.Web.Infrastructure;
using SchoolMS.Web.Security;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // Windows Service: run from the install folder, not C:\Windows\System32.
    ContentRootPath = Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService()
        ? AppContext.BaseDirectory
        : null,
});

builder.Host.UseWindowsService(o => o.ServiceName = "SchoolMS");

// An installed copy keeps its machine settings (connection string with the generated password, data folder) in
// C:\ProgramData\SchoolMS\config\appsettings.Local.json, written by the installer and readable only by admins.
// Environment variables and the command line still win.
builder.Configuration
    .AddJsonFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SchoolMS", "config", "appsettings.Local.json"), optional: true)
    .AddEnvironmentVariables()
    .AddCommandLine(args);

var dataRoot = builder.Configuration["Storage:DataRoot"];
var paths = new StoragePaths(string.IsNullOrWhiteSpace(dataRoot) ? builder.Environment.ContentRootPath : dataRoot);
paths.EnsureCreated();

// Kestrel on all interfaces so other PCs on the LAN can connect.
builder.WebHost.UseUrls(builder.Configuration["Urls"] ?? "http://0.0.0.0:5080");

builder.Services.AddSerilog((services, lc) => lc
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    // The console only shows warnings and errors; everything is in the log files.
    .WriteTo.Console(restrictedToMinimumLevel: builder.Configuration.GetValue("Logging:ConsoleLevel", Serilog.Events.LogEventLevel.Warning))
    .WriteTo.File(Path.Combine(paths.Logs, "schoolms-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}"));

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMudServices(o =>
{
    o.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomRight;
    o.SnackbarConfiguration.ShowCloseIcon = true;
    o.SnackbarConfiguration.VisibleStateDuration = 4000;
});

builder.Services.AddApplication();
// Development runs without a licence unless Licensing:DevUnlimited is false. Release builds always check.
var devUnlimitedLicense = builder.Environment.IsDevelopment() && builder.Configuration.GetValue("Licensing:DevUnlimited", true);
builder.Services.AddInfrastructure(builder.Configuration, paths, devUnlimitedLicense);
builder.Services.AddWebServices();
builder.Services.AddSingleton<SecurityWarnings>();

// Auth: Identity cookies + permission policies.
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<AuthenticationStateProvider, RevalidatingAuthStateProvider>();
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/account/login";
    o.LogoutPath = "/account/logout";
    o.AccessDeniedPath = "/account/access-denied";
    o.ExpireTimeSpan = TimeSpan.FromHours(10);
    o.SlidingExpiration = true;
    o.Cookie.Name = "SchoolMS.Auth";
});
builder.Services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, AppClaimsPrincipalFactory>();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
// Modules the licence does not include lose their permissions (pages, menu, buttons, downloads, services).
builder.Services.AddTransient<Microsoft.AspNetCore.Authentication.IClaimsTransformation, LicensedPermissionsTransformation>();
builder.Services.AddAuthorization();

builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<CurrentUser>());
builder.Services.AddScoped<CircuitHandler, UserCircuitHandler>();

// Keep auth cookies valid across restarts of the Windows service.
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("SchoolMS")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(paths.Data, "keys")));
// On Windows the key files are encrypted for this computer (any account on it, so the service and upgrades still read them).
if (OperatingSystem.IsWindows()) dataProtection.ProtectKeysWithDpapi(protectToLocalMachine: true);

var app = builder.Build();

// Command-line modes used by the installer: --backup (before an upgrade) and --migrate (after copying new files).
if (args.Contains("--backup") || args.Contains("--migrate"))
{
    try
    {
        if (args.Contains("--backup"))
        {
            var file = await app.Services.GetRequiredService<IBackupEngine>().BackupAsync(BackupKind.BeforeUpgrade);
            Console.WriteLine($"Backup written: {file.Name}");
        }
        if (args.Contains("--migrate"))
        {
            await app.Services.InitialiseDatabaseAsync();
            Console.WriteLine("Database is up to date.");
        }
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex.Message);
        Log.Error(ex, "Command-line task failed");
        return 1;
    }
}

await app.Services.InitialiseDatabaseAsync();
app.Services.GetRequiredService<SecurityWarnings>().Items =
    await SchoolMS.Infrastructure.Security.SecurityCheck.RunAsync(app.Services, app.Environment.IsDevelopment());
// DevSeed=false lets you try the first-run wizard in development.
if (app.Environment.IsDevelopment() && app.Configuration.GetValue("DevSeed", true))
{
    await app.Services.SeedDevelopmentDataAsync();
    // Phase 9 performance check: DevSeed:PerfStudents=2000 tops the school up to 2,000 students and 24,000 vouchers.
    if (app.Configuration.GetValue("DevSeed:PerfStudents", 0) is > 0 and var perfStudents)
        await app.Services.SeedPerformanceDataAsync(perfStudents);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseSerilogRequestLogging(o => o.GetLevel = (ctx, _, ex) =>
    ex is not null || ctx.Response.StatusCode >= 500 ? Serilog.Events.LogEventLevel.Error : Serilog.Events.LogEventLevel.Debug);

app.UseAuthentication();
app.UseMiddleware<CurrentUserMiddleware>();
app.UseMiddleware<SetupRedirectMiddleware>();
app.UseAuthorization();
app.UseMiddleware<AppExceptionMiddleware>();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();
app.MapAppEndpoints();
app.MapStudentEndpoints();
app.MapFeeEndpoints();
app.MapAttendanceEndpoints();
app.MapExamEndpoints();
app.MapPayrollEndpoints();

// One short line in the console; details go to the log files.
app.Lifetime.ApplicationStarted.Register(() =>
{
    var port = new Uri((app.Configuration["Urls"] ?? "http://0.0.0.0:5080").Split(';')[0].Replace("0.0.0.0", "localhost", StringComparison.Ordinal)
        .Replace("*", "localhost", StringComparison.Ordinal).Replace("+", "localhost", StringComparison.Ordinal)).Port;
    Console.WriteLine($"SchoolMS is running: open http://localhost:{port}   (logs: {paths.Logs})   Press Ctrl+C to stop.");
});

await app.RunAsync();
return 0;

public partial class Program;
