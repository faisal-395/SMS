using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SchoolMS.Application.Abstractions;
using SchoolMS.Licensing;

namespace SchoolMS.Infrastructure.Persistence;

/// <summary>Used by `dotnet ef` only.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
                 ?? "Host=localhost;Database=schoolms_dev;Username=postgres;Password=postgres";
        var options = new DbContextOptionsBuilder<AppDbContext>();
        DependencyInjection.ConfigureDb(options, cs);
        return new AppDbContext(options.Options, new NoSchool(), new NoUser(), new NoLicense(), new SystemClock());
    }

    private sealed class NoSchool : ICurrentSchool
    {
        public Guid SchoolId => Guid.Empty;
        public SchoolInfo? School => null;
        public Task RefreshAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class NoUser : ICurrentUser
    {
        public Guid? UserId => null;
        public string UserName => "design-time";
        public bool IsAuthenticated => false;
        public Guid? StaffId => null;
        public bool IsInRole(string role) => false;
        public bool HasPermission(string permission) => false;
    }

    private sealed class NoLicense : ILicenseService
    {
        public LicenseStatus Status => LicenseStatus.Valid;
        public int MaxStudents => int.MaxValue;
        public DateOnly? ExpiresOn => null;
        public string? SchoolName => null;
        public string? Message => null;
        public Task RefreshAsync(CancellationToken ct = default) => Task.CompletedTask;
    }
}
