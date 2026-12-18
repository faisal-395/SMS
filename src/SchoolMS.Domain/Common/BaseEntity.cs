namespace SchoolMS.Domain.Common;

/// <summary>Base for every persisted entity. Scoped to a school and soft-deletable.</summary>
public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid SchoolId { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public bool IsDeleted { get; set; }
}

/// <summary>Marker: changes to this entity are written to the audit log.</summary>
public interface IAuditable;

/// <summary>Marker: this entity may still be written while the licence is read-only (system bookkeeping).</summary>
public interface IAlwaysWritable;

/// <summary>
/// Marker: rows are never edited or deleted after insert. Only the properties listed in
/// <see cref="AllowedUpdates"/> (e.g. reversal fields) may change.
/// </summary>
public interface IAppendOnly
{
    static abstract IReadOnlySet<string> AllowedUpdates { get; }
}
