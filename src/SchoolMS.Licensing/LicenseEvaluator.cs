namespace SchoolMS.Licensing;

public sealed record LicenseEvaluation(LicenseStatus Status, string? Message);

/// <summary>Pure rules that turn a licence (or its absence) into a status. No I/O, so every rule is unit-tested.</summary>
public static class LicenseEvaluator
{
    public const int ExpiringSoonDays = 30;
    /// <summary>How far the clock may go back (time-zone changes, small corrections) before it counts as tampering.</summary>
    public const int ClockToleranceDays = 2;

    public static LicenseEvaluation Evaluate(SignedLicense? license, bool signatureValid, string machineId, DateOnly today, DateOnly? lastSeen)
    {
        if (license is null) return new(LicenseStatus.Invalid, "SchoolMS is not activated on this computer.");
        if (!signatureValid) return new(LicenseStatus.Invalid, "The licence file is not genuine or has been changed.");
        var l = license.License;
        if (!string.Equals(MachineId.Normalise(l.MachineId), MachineId.Normalise(machineId), StringComparison.Ordinal))
            return new(LicenseStatus.Invalid, "The licence was issued for a different computer.");
        if (lastSeen is { } seen && today < seen.AddDays(-ClockToleranceDays))
            return new(LicenseStatus.Invalid, $"The computer's date ({today:dd MMM yyyy}) is earlier than a date already used ({seen:dd MMM yyyy}). Please correct the date and time.");
        if (today < l.IssuedAt.AddDays(-ClockToleranceDays))
            return new(LicenseStatus.Invalid, "The computer's date is earlier than the licence issue date. Please correct the date and time.");
        if (today > l.ExpiresAt) return new(LicenseStatus.Expired, $"The licence expired on {l.ExpiresAt:dd MMM yyyy}.");
        if (l.ExpiresAt.DayNumber - today.DayNumber <= ExpiringSoonDays) return new(LicenseStatus.ExpiringSoon, null);
        return new(LicenseStatus.Valid, null);
    }
}
