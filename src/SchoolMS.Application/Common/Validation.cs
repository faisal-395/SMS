namespace SchoolMS.Application.Common;

public static class Validation
{
    /// <summary>Pakistani CNIC / B-Form: 12345-1234567-1 (dashes optional).</summary>
    public const string CnicPattern = @"^\d{5}-?\d{7}-?\d$";
    /// <summary>Pakistani mobile: 03001234567, 0300-1234567 or +923001234567.</summary>
    public const string MobilePattern = @"^(\+92|0092|0)?3\d{2}-?\d{7}$";

    /// <summary>Normalises a mobile number to 03001234567 (used for SMS and matching).</summary>
    public static string? NormaliseMobile(string? mobile)
    {
        if (string.IsNullOrWhiteSpace(mobile)) return null;
        var digits = new string(mobile.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("0092")) digits = "0" + digits[4..];
        else if (digits.StartsWith("92") && digits.Length == 12) digits = "0" + digits[2..];
        return digits;
    }

    /// <summary>Normalises a CNIC to 12345-1234567-1.</summary>
    public static string? NormaliseCnic(string? cnic)
    {
        if (string.IsNullOrWhiteSpace(cnic)) return null;
        var d = new string(cnic.Where(char.IsDigit).ToArray());
        return d.Length == 13 ? $"{d[..5]}-{d[5..12]}-{d[12]}" : cnic.Trim();
    }
}

public static class QueryFilters
{
    public const string Tenant = "Tenant";
    public const string SoftDelete = "SoftDelete";
}
