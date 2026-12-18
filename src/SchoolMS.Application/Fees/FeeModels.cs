using FluentValidation;
using SchoolMS.Domain.Fees;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Fees;

public sealed record FeeHeadRow(Guid Id, string Name, FeeFrequency Frequency, string? Months, bool SiblingDiscount, bool IsActive, int DisplayOrder)
{
    public string FrequencyLabel => FeeLabels.Frequency(Frequency, Months);
}

public sealed class FeeHeadModel
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = "";
    public FeeFrequency Frequency { get; set; } = FeeFrequency.Monthly;
    public IReadOnlyCollection<int> Months { get; set; } = [];
    public bool SiblingDiscount { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class FeeHeadValidator : AbstractValidator<FeeHeadModel>
{
    public FeeHeadValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Months).NotEmpty().When(x => x.Frequency == FeeFrequency.CustomMonths).WithMessage("Pick at least one month.");
        RuleForEach(x => x.Months).InclusiveBetween(1, 12);
    }
}

public sealed class StructureClassRow
{
    public Guid ClassId { get; init; }
    public string ClassName { get; init; } = "";
    public Dictionary<Guid, decimal?> Amounts { get; init; } = [];
    public decimal MonthlyTotal(IEnumerable<FeeHeadRow> heads) =>
        heads.Where(h => h.Frequency == FeeFrequency.Monthly).Sum(h => Amounts.GetValueOrDefault(h.Id) ?? 0);
}

public sealed record FeeStructureGrid(Guid SessionId, IReadOnlyList<FeeHeadRow> Heads, IReadOnlyList<StructureClassRow> Classes);

public sealed class FeeSettingsModel
{
    public int DueDay { get; set; } = 10;
    public LateFineKind LateFineKind { get; set; } = LateFineKind.Fixed;
    public decimal LateFineAmount { get; set; } = 200;
    public decimal LateFineCap { get; set; } = 500;
    public string? BankName { get; set; }
    public string? AccountTitle { get; set; }
    public string? AccountNo { get; set; }
    public string? VoucherNote { get; set; }
    public bool SiblingRuleEnabled { get; set; } = true;
    public decimal SecondChildPercent { get; set; } = 10;
    public decimal ThirdChildPercent { get; set; } = 20;
    public bool FamilyVouchers { get; set; }
}

public sealed class FeeSettingsValidator : AbstractValidator<FeeSettingsModel>
{
    public FeeSettingsValidator()
    {
        RuleFor(x => x.DueDay).InclusiveBetween(1, 28).WithMessage("Due day must be between 1 and 28.");
        RuleFor(x => x.LateFineAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.LateFineCap).GreaterThanOrEqualTo(0);
        RuleFor(x => x.SecondChildPercent).InclusiveBetween(0, 100);
        RuleFor(x => x.ThirdChildPercent).InclusiveBetween(0, 100);
        RuleFor(x => x.BankName).MaximumLength(100);
        RuleFor(x => x.AccountTitle).MaximumLength(100);
        RuleFor(x => x.AccountNo).MaximumLength(50);
        RuleFor(x => x.VoucherNote).MaximumLength(300);
    }
}

public sealed class ConcessionModel
{
    public Guid? Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid FeeHeadId { get; set; }
    public ConcessionKind Kind { get; set; } = ConcessionKind.Percentage;
    public decimal Value { get; set; }
    public ConcessionReason Reason { get; set; } = ConcessionReason.Custom;
    public string? Note { get; set; }
    public DateOnly? ValidUntil { get; set; }
}

public sealed class ConcessionValidator : AbstractValidator<ConcessionModel>
{
    public ConcessionValidator()
    {
        RuleFor(x => x.StudentId).NotEmpty();
        RuleFor(x => x.FeeHeadId).NotEmpty().WithMessage("Select a fee head.");
        RuleFor(x => x.Value).GreaterThan(0);
        RuleFor(x => x.Value).LessThanOrEqualTo(100).When(x => x.Kind == ConcessionKind.Percentage).WithMessage("A percentage cannot be more than 100.");
        RuleFor(x => x.Note).NotEmpty().When(x => x.Reason == ConcessionReason.Custom).WithMessage("Give a reason for a custom concession.");
        RuleFor(x => x.Note).MaximumLength(200);
    }
}

public sealed record ConcessionRow(
    Guid Id, Guid StudentId, string AdmissionNo, string StudentName, string? ClassLabel, Guid FeeHeadId, string FeeHead,
    ConcessionKind Kind, decimal Value, ConcessionReason Reason, string? Note, DateOnly? ValidUntil)
{
    public string ValueLabel => Kind == ConcessionKind.Percentage ? $"{Value:0.##}%" : Common.Money.Format(Value);
}

public sealed class ChargeModel
{
    public Guid StudentId { get; set; }
    public Guid? FeeHeadId { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public DateOnly Month { get; set; }
}

public sealed class ChargeValidator : AbstractValidator<ChargeModel>
{
    public ChargeValidator()
    {
        RuleFor(x => x.StudentId).NotEmpty();
        RuleFor(x => x.Description).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Month).NotEmpty();
    }
}

public sealed record ChargeRow(Guid Id, string Description, decimal Amount, DateOnly Month, string? VoucherNo, bool Locked);

public sealed record GenerateRequest(Guid SessionId, DateOnly Month, IReadOnlyCollection<Guid>? ClassIds = null, IReadOnlyCollection<Guid>? StudentIds = null);

public sealed record GenerateResult(int Created, int Updated, int KeptPaid, int Skipped);

public sealed record VoucherFilter(
    DateOnly? Month = null, Guid? ClassId = null, Guid? SectionId = null, VoucherStatus? Status = null, string? Search = null, Guid? StudentId = null);

public sealed record VoucherRow(
    Guid Id, string VoucherNo, Guid StudentId, string AdmissionNo, string StudentName, string ClassLabel,
    DateOnly Month, DateOnly DueDate, decimal Total, decimal Paid, VoucherStatus Status)
{
    public decimal Balance => Total - Paid;
}

public sealed record VoucherLineRow(string Description, VoucherLineKind Kind, decimal Amount, decimal Discount, decimal Net, decimal Paid);

public sealed record VoucherDetail(VoucherRow Voucher, decimal ArrearsAtIssue, IReadOnlyList<VoucherLineRow> Lines);

// ---- Collection ----

public sealed record AccountPick(
    Guid StudentId, string AdmissionNo, string Name, string FatherName, string? ClassLabel, Guid FamilyId, string FamilyCode, StudentStatus Status, decimal Outstanding);

public sealed record AccountVoucher(
    Guid VoucherId, string VoucherNo, Guid StudentId, string StudentName, DateOnly Month, DateOnly DueDate,
    decimal Total, decimal Paid, decimal FinePreview)
{
    public decimal Balance => Total - Paid;
}

public sealed record AccountSummary(
    AccountPick Student, bool IsFamily, IReadOnlyList<AccountPick> Members, IReadOnlyList<AccountVoucher> Vouchers, IReadOnlyList<PaymentRow> RecentPayments)
{
    public decimal Outstanding => Vouchers.Sum(v => v.Balance);
    public decimal FineTotal => Vouchers.Sum(v => v.FinePreview);
    public decimal Payable => Outstanding + FineTotal;
}

public sealed class PaymentRequest
{
    public Guid StudentId { get; set; }
    /// <summary>Pay for all siblings in the family together.</summary>
    public bool Family { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;
    public string? Reference { get; set; }
    public string? Remarks { get; set; }
    /// <summary>Skip the late fine (Admin/Principal only).</summary>
    public bool WaiveFine { get; set; }
}

public sealed class PaymentValidator : AbstractValidator<PaymentRequest>
{
    public PaymentValidator()
    {
        RuleFor(x => x.StudentId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0).WithMessage("Enter the amount received.");
        RuleFor(x => x.Date).NotEmpty();
        RuleFor(x => x.Reference).NotEmpty().When(x => x.Method is PaymentMethod.Bank or PaymentMethod.JazzCash or PaymentMethod.Easypaisa)
            .WithMessage("Enter the transaction / reference no.");
        RuleFor(x => x.Reference).MaximumLength(60);
        RuleFor(x => x.Remarks).MaximumLength(200);
    }
}

public sealed record PaymentRow(
    Guid Id, string ReceiptNo, DateOnly Date, Guid StudentId, string StudentName, string AdmissionNo, string? ClassLabel,
    decimal Amount, PaymentMethod Method, string? Reference, string? ReceivedBy, bool IsFamily, bool IsReversed, string? ReversalReason);

// ---- Reports ----

public sealed record CollectionFilter(DateOnly From, DateOnly To, string? ReceivedBy = null, PaymentMethod? Method = null, bool IncludeReversed = true);

public sealed record CollectionReport(IReadOnlyList<PaymentRow> Rows, IReadOnlyList<(string Key, decimal Amount, int Count)> ByMethod, IReadOnlyList<(string Key, decimal Amount, int Count)> ByUser)
{
    public decimal Total => Rows.Where(r => !r.IsReversed).Sum(r => r.Amount);
    public decimal Reversed => Rows.Where(r => r.IsReversed).Sum(r => r.Amount);
}

public sealed record DefaulterFilter(Guid? ClassId = null, Guid? SectionId = null, int MinMonths = 1);

public sealed record DefaulterRow(
    Guid StudentId, string AdmissionNo, string Name, string FatherName, string? ClassLabel, string? GuardianMobile,
    int MonthsOverdue, DateOnly OldestDue, decimal Outstanding);

public sealed record LedgerEntry(DateOnly Date, string Description, string? Reference, decimal Debit, decimal Credit, decimal Balance);

public sealed record SummaryRow(Guid ClassId, string ClassName, int Vouchers, decimal Billed, decimal Collected)
{
    public decimal Outstanding => Billed - Collected;
}

public static class FeeLabels
{
    public static readonly string[] MonthNames = System.Globalization.CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames[..12];

    public static string Month(DateOnly month) => month.ToString("MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

    public static string Frequency(FeeFrequency f, string? months)
    {
        var list = string.IsNullOrWhiteSpace(months) ? "" : string.Join(", ",
            months.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(m => int.TryParse(m, out var n) && n is >= 1 and <= 12 ? MonthNames[n - 1] : m));
        return f switch
        {
            FeeFrequency.Monthly => "Monthly",
            FeeFrequency.OneTime => "One-time",
            FeeFrequency.Annual => list.Length > 0 ? $"Annual ({list})" : "Annual (session start)",
            _ => $"Months: {list}",
        };
    }

    public static string Method(PaymentMethod m) => m switch
    {
        PaymentMethod.JazzCash => "JazzCash",
        PaymentMethod.Easypaisa => "Easypaisa",
        _ => m.ToString(),
    };
}
