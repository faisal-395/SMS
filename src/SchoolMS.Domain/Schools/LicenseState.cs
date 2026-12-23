using SchoolMS.Domain.Common;

namespace SchoolMS.Domain.Schools;

/// <summary>
/// The latest date the app has seen, used to detect the system clock being turned back to stretch a licence, and the
/// first day of the free trial. System bookkeeping, so it is written even in read-only mode.
/// </summary>
public class LicenseState : BaseEntity, IAlwaysWritable
{
    public DateOnly LastSeenOn { get; set; }
    /// <summary>Day 1 of the free trial: the first day SchoolMS ran here. Null on databases from before the trial existed.</summary>
    public DateOnly? TrialStartedOn { get; set; }
}
