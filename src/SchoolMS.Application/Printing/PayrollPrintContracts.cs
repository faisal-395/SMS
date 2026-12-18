using SchoolMS.Application.Payroll;

namespace SchoolMS.Application.Printing;

public sealed record SalarySlipPrint(
    string SlipNo, DateOnly Month, string EmployeeNo, string Name, string? FatherName, string Designation, string? Cnic, DateOnly JoinDate,
    decimal BasicSalary, decimal PayableBasic, int DaysInMonth, int DaysAbsent, int DaysLate, int DaysLeave, decimal UnpaidDays,
    IReadOnlyList<PayLine> Lines, decimal Allowances, decimal Deductions, decimal Net, string NetInWords,
    string Status, DateOnly? PaidOn, string? PaymentMethod, string? Remarks);

public sealed record SalarySlipsData(SchoolHeader School, string? PrincipalName, IReadOnlyList<SalarySlipPrint> Slips);

public sealed record SalarySheetData(SchoolHeader School, DateOnly Month, IReadOnlyList<SlipRow> Rows);

public partial interface IPdfRenderer
{
    byte[] SalarySlips(SalarySlipsData data);
    byte[] SalarySheet(SalarySheetData data);
}
