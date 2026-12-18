using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Common;
using SchoolMS.Domain.Staffing;

namespace SchoolMS.Domain.Payroll;

/// <summary>One record per staff member per date. Uses the same statuses as student attendance.</summary>
public class StaffAttendance : BaseEntity
{
    public Guid StaffId { get; set; }
    public Staff? Staff { get; set; }
    public DateOnly Date { get; set; }
    public AttendanceStatus Status { get; set; }
    public string? Remarks { get; set; }
}

public enum SalaryComponentKind { Allowance, Deduction }

public enum SalaryCalcType { Fixed, PercentOfBasic }

/// <summary>
/// A recurring allowance or deduction (house rent, conveyance, provident fund, EOBI…).
/// With no <see cref="StaffId"/> it applies to every staff member; otherwise to that person only.
/// </summary>
public class SalaryComponent : BaseEntity, IAuditable
{
    public string Name { get; set; } = "";
    public SalaryComponentKind Kind { get; set; }
    public SalaryCalcType CalcType { get; set; }
    /// <summary>Rupees for Fixed, percent of basic for PercentOfBasic.</summary>
    public decimal Amount { get; set; }
    public Guid? StaffId { get; set; }
    public Staff? Staff { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>How absences reduce salary. One row per school.</summary>
public class PayrollSettings : BaseEntity, IAuditable
{
    public bool DeductAbsences { get; set; } = true;
    /// <summary>Absences per month that are not deducted.</summary>
    public int FreeAbsencesPerMonth { get; set; } = 1;
    /// <summary>This many lates count as one absence (0 = lates never count).</summary>
    public int LatesPerAbsence { get; set; } = 3;
    /// <summary>Leave (approved) is paid unless this is set.</summary>
    public bool DeductLeave { get; set; }
}

public enum SalarySlipStatus { Draft, Finalized, Paid }

/// <summary>A staff member's salary for one month. Editable while Draft; read-only once finalized.</summary>
public class SalarySlip : BaseEntity, IAuditable
{
    public string SlipNo { get; set; } = "";
    public Guid StaffId { get; set; }
    public Staff? Staff { get; set; }
    /// <summary>First day of the salary month.</summary>
    public DateOnly Month { get; set; }
    public decimal BasicSalary { get; set; }
    /// <summary>Basic actually payable (pro-rated when the person joined mid-month).</summary>
    public decimal PayableBasic { get; set; }
    public int DaysInMonth { get; set; }
    public int DaysPresent { get; set; }
    public int DaysAbsent { get; set; }
    public int DaysLate { get; set; }
    public int DaysLeave { get; set; }
    public decimal UnpaidDays { get; set; }
    public decimal Allowances { get; set; }
    public decimal Deductions { get; set; }
    public decimal NetSalary { get; set; }
    public SalarySlipStatus Status { get; set; }
    public DateTime? FinalizedAt { get; set; }
    public string? FinalizedBy { get; set; }
    public DateOnly? PaidOn { get; set; }
    public string? PaymentMethod { get; set; }
    public string? PaymentReference { get; set; }
    public string? Remarks { get; set; }
    public List<SalarySlipLine> Lines { get; set; } = [];
}

/// <summary>An allowance or deduction on a slip. Manual lines (bonus, advance) survive regeneration.</summary>
public class SalarySlipLine : BaseEntity
{
    public Guid SlipId { get; set; }
    public SalarySlip? Slip { get; set; }
    public string Name { get; set; } = "";
    public SalaryComponentKind Kind { get; set; }
    public decimal Amount { get; set; }
    public bool IsManual { get; set; }
    /// <summary>The automatic absence deduction line.</summary>
    public bool IsAbsenceDeduction { get; set; }
    public int DisplayOrder { get; set; }
}
