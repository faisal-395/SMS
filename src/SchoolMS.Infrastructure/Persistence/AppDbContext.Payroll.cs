using Microsoft.EntityFrameworkCore;
using SchoolMS.Domain.Payroll;

namespace SchoolMS.Infrastructure.Persistence;

public partial class AppDbContext
{
    public DbSet<StaffAttendance> StaffAttendance => Set<StaffAttendance>();
    public DbSet<SalaryComponent> SalaryComponents => Set<SalaryComponent>();
    public DbSet<PayrollSettings> PayrollSettings => Set<PayrollSettings>();
    public DbSet<SalarySlip> SalarySlips => Set<SalarySlip>();
    public DbSet<SalarySlipLine> SalarySlipLines => Set<SalarySlipLine>();
}
