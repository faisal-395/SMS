using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolMS.Domain.Fees;

namespace SchoolMS.Infrastructure.Persistence.Configurations;

internal sealed class FeeHeadConfiguration : IEntityTypeConfiguration<FeeHead>
{
    public void Configure(EntityTypeBuilder<FeeHead> b)
    {
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.Months).HasMaxLength(40);
        b.Property(x => x.Frequency).HasConversion<string>().HasMaxLength(20);
        b.Ignore(x => x.MonthList);
        b.HasIndex(x => new { x.SchoolId, x.Name }).IsUnique().HasFilter(Sql.NotDeleted);
    }
}

internal sealed class FeeStructureConfiguration : IEntityTypeConfiguration<FeeStructure>
{
    public void Configure(EntityTypeBuilder<FeeStructure> b)
    {
        b.HasIndex(x => new { x.SessionId, x.ClassId, x.FeeHeadId }).IsUnique().HasFilter(Sql.NotDeleted);
    }
}

internal sealed class ConcessionConfiguration : IEntityTypeConfiguration<Concession>
{
    public void Configure(EntityTypeBuilder<Concession> b)
    {
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Reason).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Note).HasMaxLength(200);
        b.HasIndex(x => x.StudentId);
    }
}

internal sealed class FeeSettingsConfiguration : IEntityTypeConfiguration<FeeSettings>
{
    public void Configure(EntityTypeBuilder<FeeSettings> b)
    {
        b.ToTable("fee_settings");
        b.Property(x => x.LateFineKind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.BankName).HasMaxLength(100);
        b.Property(x => x.AccountTitle).HasMaxLength(100);
        b.Property(x => x.AccountNo).HasMaxLength(50);
        b.Property(x => x.VoucherNote).HasMaxLength(300);
        b.HasIndex(x => x.SchoolId).IsUnique().HasFilter(Sql.NotDeleted);
    }
}

internal sealed class StudentChargeConfiguration : IEntityTypeConfiguration<StudentCharge>
{
    public void Configure(EntityTypeBuilder<StudentCharge> b)
    {
        b.Property(x => x.Description).HasMaxLength(150);
        b.HasIndex(x => new { x.StudentId, x.Month });
    }
}

internal sealed class FeeVoucherConfiguration : IEntityTypeConfiguration<FeeVoucher>
{
    public void Configure(EntityTypeBuilder<FeeVoucher> b)
    {
        b.Property(x => x.VoucherNo).HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.SchoolId, x.VoucherNo }).IsUnique().HasFilter(Sql.NotDeleted);
        // One voucher per student per month (cancelled ones are soft-deleted).
        b.HasIndex(x => new { x.StudentId, x.Month }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasIndex(x => new { x.Month, x.SectionId });
        b.HasMany(x => x.Lines).WithOne(x => x.Voucher).HasForeignKey(x => x.VoucherId);
    }
}

internal sealed class FeeVoucherLineConfiguration : IEntityTypeConfiguration<FeeVoucherLine>
{
    public void Configure(EntityTypeBuilder<FeeVoucherLine> b)
    {
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Description).HasMaxLength(150);
    }
}

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        b.Property(x => x.ReceiptNo).HasMaxLength(20);
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Reference).HasMaxLength(60);
        b.Property(x => x.Remarks).HasMaxLength(200);
        b.Property(x => x.ReversedBy).HasMaxLength(100);
        b.Property(x => x.ReversalReason).HasMaxLength(300);
        b.HasIndex(x => new { x.SchoolId, x.ReceiptNo }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasIndex(x => x.Date);
        b.HasIndex(x => x.StudentId);
        b.HasMany(x => x.Allocations).WithOne(x => x.Payment).HasForeignKey(x => x.PaymentId);
    }
}

internal sealed class PaymentAllocationConfiguration : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> b)
    {
        b.HasIndex(x => x.VoucherLineId);
    }
}
