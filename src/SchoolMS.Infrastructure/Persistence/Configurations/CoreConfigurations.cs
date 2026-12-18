using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolMS.Domain.Auditing;
using SchoolMS.Domain.Schools;
using SchoolMS.Infrastructure.Identity;

namespace SchoolMS.Infrastructure.Persistence.Configurations;

internal sealed class LicenseStateConfiguration : IEntityTypeConfiguration<LicenseState>
{
    public void Configure(EntityTypeBuilder<LicenseState> b)
    {
        b.ToTable("license_state");
        b.HasIndex(x => x.SchoolId).IsUnique().HasFilter(Sql.NotDeleted);
    }
}

internal sealed class SchoolConfiguration : IEntityTypeConfiguration<School>
{
    public void Configure(EntityTypeBuilder<School> b)
    {
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.AdmissionNoPrefix).HasMaxLength(20);
    }
}

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.Property(x => x.OldValues).HasColumnType("jsonb").Unbounded();
        b.Property(x => x.NewValues).HasColumnType("jsonb").Unbounded();
        b.Property(x => x.EntityName).HasMaxLength(100);
        b.Property(x => x.Action).HasMaxLength(20);
        b.HasIndex(x => new { x.EntityName, x.EntityId });
        b.HasIndex(x => x.Timestamp);
    }
}

internal sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> b)
    {
        b.Property(x => x.FullName).HasMaxLength(150);
        b.HasIndex(x => x.SchoolId);
    }
}
