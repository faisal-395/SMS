namespace SchoolMS.Domain.Common;

/// <summary>Per-school counters for admission, voucher, receipt and certificate numbers.</summary>
public class NumberSequence
{
    public Guid SchoolId { get; set; }
    public string Key { get; set; } = "";
    public long NextValue { get; set; } = 1;
}
