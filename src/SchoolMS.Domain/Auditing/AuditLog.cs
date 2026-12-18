using SchoolMS.Domain.Common;

namespace SchoolMS.Domain.Auditing;

public class AuditLog : BaseEntity, IAlwaysWritable
{
    public string? UserName { get; set; }
    public string EntityName { get; set; } = "";
    public Guid EntityId { get; set; }
    /// <summary>Added, Modified or Deleted.</summary>
    public string Action { get; set; } = "";
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }
    public DateTime Timestamp { get; set; }
}
