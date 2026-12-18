using SchoolMS.Domain.Common;

namespace SchoolMS.Domain.Schools;

/// <summary>
/// The latest date the app has seen, used to detect the system clock being turned back to stretch a licence.
/// System bookkeeping, so it is written even in read-only mode.
/// </summary>
public class LicenseState : BaseEntity, IAlwaysWritable
{
    public DateOnly LastSeenOn { get; set; }
}
