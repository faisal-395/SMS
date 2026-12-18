using Microsoft.EntityFrameworkCore;
using SchoolMS.Domain.Fees;

namespace SchoolMS.Application.Abstractions;

public partial interface IAppDbContext
{
    DbSet<FeeHead> FeeHeads { get; }
    DbSet<FeeStructure> FeeStructures { get; }
    DbSet<Concession> Concessions { get; }
    DbSet<FeeSettings> FeeSettings { get; }
    DbSet<StudentCharge> StudentCharges { get; }
    DbSet<FeeVoucher> FeeVouchers { get; }
    DbSet<FeeVoucherLine> FeeVoucherLines { get; }
    DbSet<Payment> Payments { get; }
    DbSet<PaymentAllocation> PaymentAllocations { get; }
}
