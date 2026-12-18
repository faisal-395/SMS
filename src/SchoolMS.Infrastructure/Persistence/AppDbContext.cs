using System.Linq.Expressions;
using System.Reflection;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Domain.Auditing;
using SchoolMS.Domain.Common;
using SchoolMS.Domain.Schools;
using SchoolMS.Infrastructure.Identity;
using SchoolMS.Infrastructure.Persistence.Interceptors;
using SchoolMS.Licensing;

namespace SchoolMS.Infrastructure.Persistence;

public partial class AppDbContext(
    DbContextOptions<AppDbContext> options,
    ICurrentSchool currentSchool,
    ICurrentUser currentUser,
    ILicenseService license,
    IClock clock)
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>(options), IAppDbContext
{
    public const string TenantFilter = Application.Common.QueryFilters.Tenant;
    public const string SoftDeleteFilter = Application.Common.QueryFilters.SoftDelete;

    /// <summary>Read by the global query filter; EF parameterises it per context instance.</summary>
    public Guid CurrentSchoolId => currentSchool.SchoolId;

    public DbSet<School> Schools => Set<School>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<LicenseState> LicenseStates => Set<LicenseState>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.AddInterceptors(
            new LicenseReadOnlyInterceptor(license),
            new AuditSaveChangesInterceptor(currentUser, currentSchool, clock));
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(12, 2);
        configurationBuilder.Properties<string>().HaveMaxLength(500);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Identity sets PascalCase table names explicitly; keep everything snake_case.
        builder.Entity<ApplicationUser>().ToTable("users");
        builder.Entity<ApplicationRole>().ToTable("roles");
        builder.Entity<Microsoft.AspNetCore.Identity.IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<Microsoft.AspNetCore.Identity.IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<Microsoft.AspNetCore.Identity.IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<Microsoft.AspNetCore.Identity.IdentityRoleClaim<Guid>>().ToTable("role_claims");
        builder.Entity<Microsoft.AspNetCore.Identity.IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            // Never cascade: rows are soft-deleted and history must stay intact.
            foreach (var fk in entityType.GetForeignKeys().Where(fk => !fk.IsOwnership && fk.DeleteBehavior == DeleteBehavior.Cascade
                         && typeof(BaseEntity).IsAssignableFrom(fk.DeclaringEntityType.ClrType)))
            {
                fk.DeleteBehavior = DeleteBehavior.Restrict;
            }

            var clr = entityType.ClrType;
            if (!typeof(BaseEntity).IsAssignableFrom(clr) || entityType.BaseType is not null) continue;

            builder.Entity(clr).HasIndex(nameof(BaseEntity.SchoolId));
            ApplyFiltersMethod.MakeGenericMethod(clr).Invoke(this, [builder]);
        }
    }

    private static readonly MethodInfo ApplyFiltersMethod =
        typeof(AppDbContext).GetMethod(nameof(ApplyFilters), BindingFlags.NonPublic | BindingFlags.Instance)!;

    [Obfuscation(Exclude = true)] // found by name above
    private void ApplyFilters<T>(ModelBuilder builder) where T : BaseEntity
    {
        var entity = builder.Entity<T>();
        if (typeof(T) == typeof(School))
        {
            // The school row is its own tenant.
            entity.HasQueryFilter(TenantFilter, e => e.Id == CurrentSchoolId);
        }
        else
        {
            entity.HasQueryFilter(TenantFilter, e => e.SchoolId == CurrentSchoolId);
        }
        entity.HasQueryFilter(SoftDeleteFilter, e => !e.IsDeleted);
    }
}
