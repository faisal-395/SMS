namespace SchoolMS.Application.Printing;

public sealed record VoucherPrintLine(string Description, decimal Amount, decimal Discount, decimal Net);

/// <summary>One voucher (printed three times: Bank / School / Student copy).</summary>
public sealed record VoucherCopyData(
    string VoucherNo, string? Title, string StudentName, string FatherName, string AdmissionNo, string ClassLabel, string FamilyCode,
    string MonthLabel, DateOnly IssueDate, DateOnly DueDate, IReadOnlyList<VoucherPrintLine> Lines,
    decimal CurrentDue, decimal Arrears, decimal Fine, string? Covers, bool IsPaid)
{
    public decimal Payable => CurrentDue + Arrears;
    public decimal PayableAfterDue => Payable + Fine;
}

public sealed record VouchersPrintData(
    SchoolHeader School, string? BankName, string? AccountTitle, string? AccountNo, string? Note, string? FineNote,
    IReadOnlyList<VoucherCopyData> Vouchers, string AfterDueLabel = "Payable after due date");

public sealed record ReceiptLine(string Description, decimal Amount);

public sealed record ReceiptData(
    SchoolHeader School, string ReceiptNo, DateOnly Date, string StudentName, string FatherName, string AdmissionNo, string? ClassLabel,
    bool IsFamily, string Method, string? Reference, decimal Amount, IReadOnlyList<ReceiptLine> Lines, decimal BalanceNow,
    string? ReceivedBy, bool IsReversed, string? ReversalReason);

public partial interface IPdfRenderer
{
    /// <summary>A4 landscape, one voucher per page with Bank / School / Student copies side by side.</summary>
    byte[] FeeVouchers(VouchersPrintData data);

    /// <summary>Half-A4 receipt, or an 80 mm thermal receipt.</summary>
    byte[] Receipt(ReceiptData data, bool thermal);
}
