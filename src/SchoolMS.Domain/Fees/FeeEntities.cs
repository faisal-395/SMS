using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Common;
using SchoolMS.Domain.Students;

namespace SchoolMS.Domain.Fees;

public enum FeeFrequency
{
    Monthly,
    /// <summary>Charged once per student (e.g. admission fee), on the first voucher after admission.</summary>
    OneTime,
    /// <summary>Charged once a year in the session's first month, or in the month set on the head.</summary>
    Annual,
    /// <summary>Charged in the listed months only.</summary>
    CustomMonths,
}

/// <summary>Tuition, Admission, Annual, Exam, Transport, …</summary>
public class FeeHead : BaseEntity
{
    public string Name { get; set; } = "";
    public FeeFrequency Frequency { get; set; } = FeeFrequency.Monthly;
    /// <summary>Calendar months (1–12), comma separated, for Annual and CustomMonths heads.</summary>
    public string? Months { get; set; }
    /// <summary>The automatic sibling discount applies to this head (usually only tuition).</summary>
    public bool SiblingDiscount { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;

    public IReadOnlyList<int> MonthList =>
        string.IsNullOrWhiteSpace(Months) ? [] :
        Months.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
              .Select(m => int.TryParse(m, out var n) ? n : 0).Where(n => n is >= 1 and <= 12).Distinct().Order().ToList();
}

/// <summary>Amount of a head for a class in a session.</summary>
public class FeeStructure : BaseEntity, IAuditable
{
    public Guid SessionId { get; set; }
    public AcademicSession? Session { get; set; }
    public Guid ClassId { get; set; }
    public SchoolClass? Class { get; set; }
    public Guid FeeHeadId { get; set; }
    public FeeHead? FeeHead { get; set; }
    public decimal Amount { get; set; }
}

public enum ConcessionKind { Percentage, Fixed }

public enum ConcessionReason { Sibling, StaffChild, Orphan, Merit, Custom }

/// <summary>A per-student discount on one fee head.</summary>
public class Concession : BaseEntity, IAuditable
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid FeeHeadId { get; set; }
    public FeeHead? FeeHead { get; set; }
    public ConcessionKind Kind { get; set; }
    /// <summary>Percent (0–100) or rupees, depending on <see cref="Kind"/>.</summary>
    public decimal Value { get; set; }
    public ConcessionReason Reason { get; set; }
    public string? Note { get; set; }
    public DateOnly? ValidUntil { get; set; }
}

public enum LateFineKind { None, Fixed, PerDay }

/// <summary>One row per school.</summary>
public class FeeSettings : BaseEntity, IAuditable
{
    public int DueDay { get; set; } = 10;
    public LateFineKind LateFineKind { get; set; } = LateFineKind.Fixed;
    public decimal LateFineAmount { get; set; } = 200;
    /// <summary>Maximum fine per voucher for per-day fines. 0 = no cap.</summary>
    public decimal LateFineCap { get; set; } = 500;
    public string? BankName { get; set; }
    public string? AccountTitle { get; set; }
    public string? AccountNo { get; set; }
    public string? VoucherNote { get; set; }
    public bool SiblingRuleEnabled { get; set; } = true;
    public decimal SecondChildPercent { get; set; } = 10;
    public decimal ThirdChildPercent { get; set; } = 20;
    /// <summary>Print one combined voucher per family and allow family payments.</summary>
    public bool FamilyVouchers { get; set; }
}

/// <summary>A manual one-off charge (fine, lost book, trip) billed on the voucher of <see cref="Month"/>.</summary>
public class StudentCharge : BaseEntity, IAuditable
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid? FeeHeadId { get; set; }
    public FeeHead? FeeHead { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    /// <summary>First day of the billing month.</summary>
    public DateOnly Month { get; set; }
}

public enum VoucherStatus { Unpaid, PartiallyPaid, Paid, Cancelled }

public class FeeVoucher : BaseEntity, IAuditable
{
    /// <summary>{YYMM}-{sequence}, e.g. 2612-0042.</summary>
    public string VoucherNo { get; set; } = "";
    public Guid SessionId { get; set; }
    public AcademicSession? Session { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    /// <summary>Section at the time of generation (for printing and class reports).</summary>
    public Guid SectionId { get; set; }
    public Section? Section { get; set; }
    /// <summary>First day of the billing month.</summary>
    public DateOnly Month { get; set; }
    public DateOnly IssueDate { get; set; }
    public DateOnly DueDate { get; set; }
    /// <summary>Unpaid balance of earlier vouchers when this one was generated (printed, not billed again).</summary>
    public decimal Arrears { get; set; }
    public VoucherStatus Status { get; set; }
    public List<FeeVoucherLine> Lines { get; set; } = [];
}

public enum VoucherLineKind { Fee, Charge, Fine }

public class FeeVoucherLine : BaseEntity, IAuditable
{
    public Guid VoucherId { get; set; }
    public FeeVoucher? Voucher { get; set; }
    public VoucherLineKind Kind { get; set; }
    public Guid? FeeHeadId { get; set; }
    public FeeHead? FeeHead { get; set; }
    public Guid? ChargeId { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal Discount { get; set; }
    public decimal Net { get; set; }
    public int SortOrder { get; set; }
}

public enum PaymentMethod { Cash, Bank, JazzCash, Easypaisa, Other }

/// <summary>A fee payment. Never edited or deleted: only reversed with a reason.</summary>
public class Payment : BaseEntity, IAuditable, IAppendOnly
{
    public string ReceiptNo { get; set; } = "";
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    /// <summary>Set for a combined family payment (allocations may cover siblings).</summary>
    public Guid? FamilyId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    public string? Reference { get; set; }
    public string? Remarks { get; set; }
    public bool IsReversed { get; set; }
    public DateTime? ReversedAt { get; set; }
    public string? ReversedBy { get; set; }
    public string? ReversalReason { get; set; }
    public List<PaymentAllocation> Allocations { get; set; } = [];

    public static IReadOnlySet<string> AllowedUpdates { get; } = new HashSet<string>
    {
        nameof(IsReversed), nameof(ReversedAt), nameof(ReversedBy), nameof(ReversalReason), nameof(UpdatedAt), nameof(UpdatedBy),
    };
}

/// <summary>How much of a payment went to a voucher line (oldest dues first).</summary>
public class PaymentAllocation : BaseEntity, IAppendOnly
{
    public Guid PaymentId { get; set; }
    public Payment? Payment { get; set; }
    public Guid VoucherLineId { get; set; }
    public FeeVoucherLine? VoucherLine { get; set; }
    public decimal Amount { get; set; }

    public static IReadOnlySet<string> AllowedUpdates { get; } = new HashSet<string>();
}
