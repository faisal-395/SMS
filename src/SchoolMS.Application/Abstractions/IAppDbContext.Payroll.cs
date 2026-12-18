using Microsoft.EntityFrameworkCore;
using SchoolMS.Domain.Payroll;

namespace SchoolMS.Application.Abstractions;

public partial interface IAppDbContext
{
    DbSet<StaffAttendance> StaffAttendance { get; }
    DbSet<SalaryComponent> SalaryComponents { get; }
    DbSet<PayrollSettings> PayrollSettings { get; }
    DbSet<SalarySlip> SalarySlips { get; }
    DbSet<SalarySlipLine> SalarySlipLines { get; }
}
