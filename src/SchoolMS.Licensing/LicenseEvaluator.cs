namespace SchoolMS.Licensing;

public sealed record LicenseEvaluation(LicenseStatus Status, string? Message);

/// <summary>Pure rules that turn a licence (or its absence) into a status. No I/O, so every rule is unit-tested.</summary>
public static class LicenseEvaluator
{
    public const int ExpiringSoonDays = 30;
    /// <summary>How far the clock may go back (time-zone changes, small corrections) before it counts as tampering.</summary>
    public const int ClockToleranceDays = 2;
    /// <summary>Days SchoolMS works fully without a licence, counted from the first start (like the POS trial).</summary>
    public const int TrialDays = 15;
    /// <summary>The trial shows "expiring" (amber) in its last days.</summary>
    public const int TrialWarningDays = 5;

    public static LicenseEvaluation Evaluate(SignedLicense? license, bool signatureValid, DateOnly today, DateOnly? lastSeen)
    {
        if (license is null) return new(LicenseStatus.Invalid, "SchoolMS is not activated.");
        if (!signatureValid) return new(LicenseStatus.Invalid, "The licence file is not genuine or has been changed.");
        var l = license.License;
        if (ClockTurnedBack(today, lastSeen) is { } clock) return clock;
        if (today < l.IssuedAt.AddDays(-ClockToleranceDays))
            return new(LicenseStatus.Invalid, "The computer's date is earlier than the licence issue date. Please correct the date and time.");
        if (today > l.ExpiresAt) return new(LicenseStatus.Expired, $"The licence expired on {l.ExpiresAt:dd MMM yyyy}.");
        if (l.ExpiresAt.DayNumber - today.DayNumber <= ExpiringSoonDays) return new(LicenseStatus.ExpiringSoon, null);
        return new(LicenseStatus.Valid, null);
    }

    /// <summary>
    /// No licence yet: the trial. All modules, no student limit, for <see cref="TrialDays"/> days from
    /// <paramref name="trialStarted"/>; afterwards read-only (view and print) until a licence is activated.
    /// </summary>
    public static LicenseEvaluation EvaluateTrial(DateOnly trialStarted, DateOnly today, DateOnly? lastSeen)
    {
        if (ClockTurnedBack(today, lastSeen) is { } clock) return clock;
        if (today < trialStarted.AddDays(-ClockToleranceDays))
            return new(LicenseStatus.Invalid, "The computer's date is earlier than the day SchoolMS was installed. Please correct the date and time.");
        var lastDay = TrialLastDay(trialStarted);
        if (today > lastDay) return new(LicenseStatus.Expired, $"The {TrialDays}-day trial ended on {lastDay:dd MMM yyyy}. Activate a licence to keep saving.");
        return new(lastDay.DayNumber - today.DayNumber < TrialWarningDays ? LicenseStatus.ExpiringSoon : LicenseStatus.Valid, null);
    }

    /// <summary>The last day of a trial that started on <paramref name="trialStarted"/> (day 1).</summary>
    public static DateOnly TrialLastDay(DateOnly trialStarted) => trialStarted.AddDays(TrialDays - 1);

    private static LicenseEvaluation? ClockTurnedBack(DateOnly today, DateOnly? lastSeen) =>
        lastSeen is { } seen && today < seen.AddDays(-ClockToleranceDays)
            ? new(LicenseStatus.Invalid, $"The computer's date ({today:dd MMM yyyy}) is earlier than a date already used ({seen:dd MMM yyyy}). Please correct the date and time.")
            : null;
}
