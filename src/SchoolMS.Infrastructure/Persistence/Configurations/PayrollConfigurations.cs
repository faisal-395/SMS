using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolMS.Domain.Payroll;

namespace SchoolMS.Infrastructure.Persistence.Configurations;

internal sealed class StaffAttendanceConfiguration : IEntityTypeConfiguration<StaffAttendance>
{
    public void Configure(EntityTypeBuilder<StaffAttendance> b)
    {
        b.ToTable("staff_attendance");
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Remarks).HasMaxLength(200);
        b.HasIndex(x => new { x.StaffId, x.Date }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasIndex(x => x.Date);
    }
}

internal sealed class SalaryComponentConfiguration : IEntityTypeConfiguration<SalaryComponent>
{
    public void Configure(EntityTypeBuilder<SalaryComponent> b)
    {
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.CalcType).HasConversion<string>().HasMaxLength(20);
    }
}

internal sealed class PayrollSettingsConfiguration : IEntityTypeConfiguration<PayrollSettings>
{
    public void Configure(EntityTypeBuilder<PayrollSettings> b)
    {
        b.ToTable("payroll_settings");
        b.HasIndex(x => x.SchoolId).IsUnique().HasFilter(Sql.NotDeleted);
    }
}

internal sealed class SalarySlipConfiguration : IEntityTypeConfiguration<SalarySlip>
{
    public void Configure(EntityTypeBuilder<SalarySlip> b)
    {
        b.Property(x => x.SlipNo).HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.UnpaidDays).HasColumnType("numeric(5,2)");
        b.Property(x => x.FinalizedBy).HasMaxLength(100);
        b.Property(x => x.PaymentMethod).HasMaxLength(30);
        b.Property(x => x.PaymentReference).HasMaxLength(60);
        b.Property(x => x.Remarks).HasMaxLength(300);
        b.HasIndex(x => new { x.StaffId, x.Month }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasIndex(x => new { x.SchoolId, x.SlipNo }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasMany(x => x.Lines).WithOne(x => x.Slip).HasForeignKey(x => x.SlipId);
    }
}

internal sealed class SalarySlipLineConfiguration : IEntityTypeConfiguration<SalarySlipLine>
{
    public void Configure(EntityTypeBuilder<SalarySlipLine> b)
    {
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
    }
}
