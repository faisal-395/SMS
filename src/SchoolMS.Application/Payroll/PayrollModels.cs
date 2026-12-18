using FluentValidation;
using SchoolMS.Application.Attendance;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Payroll;
using SchoolMS.Domain.Staffing;

namespace SchoolMS.Application.Payroll;

// ---- Staff attendance ----

public sealed record StaffSheetRow(Guid StaffId, string EmployeeNo, string Name, string Designation, AttendanceStatus Status, string? Remarks, bool IsSaved);

public sealed record StaffAttendanceSheet(DateOnly Date, DayKind DayKind, string? HolidayTitle, bool AlreadyMarked, IReadOnlyList<StaffSheetRow> Rows);

public sealed record StaffAttendanceEntry(Guid StaffId, AttendanceStatus Status, string? Remarks = null);

public sealed record StaffRegisterRow(Guid StaffId, string EmployeeNo, string Name, string Designation, IReadOnlyList<AttendanceStatus?> Cells, AttendanceCounts Counts);

public sealed record StaffRegister(DateOnly Month, IReadOnlyList<RegisterDay> Days, IReadOnlyList<StaffRegisterRow> Rows);

// ---- Components & settings ----

public sealed class SalaryComponentModel
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = "";
    public SalaryComponentKind Kind { get; set; } = SalaryComponentKind.Allowance;
    public SalaryCalcType CalcType { get; set; } = SalaryCalcType.Fixed;
    public decimal Amount { get; set; }
    public Guid? StaffId { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class SalaryComponentValidator : AbstractValidator<SalaryComponentModel>
{
    public SalaryComponentValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(60)
            .Must(n => !string.Equals(n?.Trim(), PayrollCalculator.AbsenceLineName, StringComparison.OrdinalIgnoreCase))
            .WithMessage("This name is reserved for the automatic absence deduction.");
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Amount).LessThanOrEqualTo(100).When(x => x.CalcType == SalaryCalcType.PercentOfBasic)
            .WithMessage("A percentage cannot be more than 100.");
        RuleFor(x => x.Amount).LessThanOrEqualTo(10_000_000);
    }
}

public sealed record SalaryComponentRow(Guid Id, string Name, SalaryComponentKind Kind, SalaryCalcType CalcType, decimal Amount,
    Guid? StaffId, string? StaffName, bool IsActive);

public sealed class PayrollSettingsModel
{
    public bool DeductAbsences { get; set; } = true;
    public int FreeAbsencesPerMonth { get; set; } = 1;
    public int LatesPerAbsence { get; set; } = 3;
    public bool DeductLeave { get; set; }
}

public sealed class PayrollSettingsValidator : AbstractValidator<PayrollSettingsModel>
{
    public PayrollSettingsValidator()
    {
        RuleFor(x => x.FreeAbsencesPerMonth).InclusiveBetween(0, 31);
        RuleFor(x => x.LatesPerAbsence).InclusiveBetween(0, 31);
    }
}

// ---- Slips ----

public sealed record GenerateResult(int Created, int Updated, int Locked, int Skipped);

public sealed record SlipRow(
    Guid Id, string SlipNo, Guid StaffId, string EmployeeNo, string Name, string Designation, decimal BasicSalary, decimal PayableBasic,
    decimal Allowances, decimal Deductions, decimal NetSalary, int DaysAbsent, int DaysLate, decimal UnpaidDays,
    SalarySlipStatus Status, DateOnly? PaidOn, string? PaymentMethod, DateOnly Month);

public sealed record MonthPayroll(DateOnly Month, IReadOnlyList<SlipRow> Slips, int StaffWithoutSlip)
{
    public decimal Net => Slips.Sum(s => s.NetSalary);
    public decimal Paid => Slips.Where(s => s.Status == SalarySlipStatus.Paid).Sum(s => s.NetSalary);
    public int Drafts => Slips.Count(s => s.Status == SalarySlipStatus.Draft);
}

public sealed class SlipLineModel
{
    public string Name { get; set; } = "";
    public SalaryComponentKind Kind { get; set; }
    public decimal Amount { get; set; }
    public bool IsManual { get; set; }
    public bool IsAbsenceDeduction { get; set; }
}

public sealed class SlipEditModel
{
    public Guid Id { get; set; }
    public string SlipNo { get; set; } = "";
    public string StaffName { get; set; } = "";
    public string Designation { get; set; } = "";
    public DateOnly Month { get; set; }
    public decimal BasicSalary { get; set; }
    public decimal PayableBasic { get; set; }
    public int DaysInMonth { get; set; }
    public int DaysAbsent { get; set; }
    public int DaysLate { get; set; }
    public int DaysLeave { get; set; }
    public decimal UnpaidDays { get; set; }
    public SalarySlipStatus Status { get; set; }
    public string? Remarks { get; set; }
    public List<SlipLineModel> Lines { get; set; } = [];

    public decimal Allowances => Lines.Where(l => l.Kind == SalaryComponentKind.Allowance).Sum(l => l.Amount);
    public decimal Deductions => Lines.Where(l => l.Kind == SalaryComponentKind.Deduction).Sum(l => l.Amount);
    public decimal Net => PayableBasic + Allowances - Deductions;
}

public sealed record MarkPaidRequest(IReadOnlyList<Guid> SlipIds, DateOnly PaidOn, string Method, string? Reference);

public static class StaffStatuses
{
    /// <summary>Staff who are paid and whose attendance is taken.</summary>
    public static readonly StaffStatus[] OnRoll = [StaffStatus.Active, StaffStatus.OnLeave];
}
