using Microsoft.EntityFrameworkCore;
using SchoolMS.Domain.Fees;

namespace SchoolMS.Infrastructure.Persistence;

public partial class AppDbContext
{
    public DbSet<FeeHead> FeeHeads => Set<FeeHead>();
    public DbSet<FeeStructure> FeeStructures => Set<FeeStructure>();
    public DbSet<Concession> Concessions => Set<Concession>();
    public DbSet<FeeSettings> FeeSettings => Set<FeeSettings>();
    public DbSet<StudentCharge> StudentCharges => Set<StudentCharge>();
    public DbSet<FeeVoucher> FeeVouchers => Set<FeeVoucher>();
    public DbSet<FeeVoucherLine> FeeVoucherLines => Set<FeeVoucherLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
}
