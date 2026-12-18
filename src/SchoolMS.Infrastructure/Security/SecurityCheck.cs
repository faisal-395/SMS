using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using SchoolMS.Infrastructure.Persistence;

namespace SchoolMS.Infrastructure.Security;

/// <summary>
/// Start-up checks for an installed copy: the database must not be reachable from the LAN and must
/// not use the well-known development password. Problems are logged as warnings; nothing is blocked.
/// </summary>
public static class SecurityCheck
{
    /// <summary>True when PostgreSQL's listen_addresses only names the local machine.</summary>
    public static bool IsLocalOnly(string? listenAddresses)
    {
        if (string.IsNullOrWhiteSpace(listenAddresses)) return true; // empty = Unix socket only
        return listenAddresses.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .All(a => a is "localhost" or "127.0.0.1" or "::1");
    }

    /// <summary>True when the connection string uses the development login (postgres/postgres).</summary>
    public static bool UsesDevelopmentPassword(string connectionString)
    {
        var b = new NpgsqlConnectionStringBuilder(connectionString);
        return string.Equals(b.Password, "postgres", StringComparison.Ordinal) ||
               string.Equals(b.Password, b.Username, StringComparison.Ordinal);
    }

    /// <summary>True when the database server is on another computer (not supported for on-prem installs).</summary>
    public static bool IsRemoteHost(string connectionString)
    {
        var host = new NpgsqlConnectionStringBuilder(connectionString).Host ?? "localhost";
        return host.Split(',').Any(h => h.Trim() is not ("localhost" or "127.0.0.1" or "::1" or "") && !h.Trim().StartsWith('/'));
    }

    public static async Task<IReadOnlyList<string>> RunAsync(IServiceProvider services, bool isDevelopment, CancellationToken ct = default)
    {
        var warnings = new List<string>();
        await using var scope = services.CreateAsyncScope();
        await using var db = scope.ServiceProvider.GetRequiredService<AppDbContextFactory>().CreateDbContext();
        var cs = db.Database.GetConnectionString() ?? "";

        if (!isDevelopment && UsesDevelopmentPassword(cs))
            warnings.Add("The database login uses the development password. Re-run the installer or set a strong password in appsettings.Local.json.");
        if (IsRemoteHost(cs))
            warnings.Add("The database is on another computer. SchoolMS expects PostgreSQL on the same PC, listening on localhost only.");
        else
        {
            try
            {
                var listen = await db.Database.SqlQueryRaw<string>("SELECT setting AS \"Value\" FROM pg_settings WHERE name = 'listen_addresses'")
                    .FirstOrDefaultAsync(ct);
                if (!IsLocalOnly(listen))
                    warnings.Add($"PostgreSQL listens on '{listen}', so other computers on the network can try to reach the database. Set listen_addresses = 'localhost' in postgresql.conf.");
            }
            catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
            {
                // Reading pg_settings needs no special rights, but never fail start-up over a check.
            }
        }

        var log = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SecurityCheck).FullName!);
        foreach (var w in warnings) log.LogWarning("Security check: {Warning}", w);
        return warnings;
    }
}
