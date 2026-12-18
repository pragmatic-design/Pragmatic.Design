namespace Pragmatic.Persistence.Auditing;

/// <summary>What the history holds of one member's change.</summary>
/// <remarks>Stored as its number: the values are the column's, and are not renumbered.</remarks>
public enum AuditRecorded
{
    /// <summary>The old and the new value.</summary>
    Values = 0,

    /// <summary>That the member changed, by its declaration (<c>AuditValue.ChangedOnly</c>): no value was ever kept.</summary>
    ChangedOnly = 1,

    /// <summary>The values were kept and an erasure of the member's subject replaced them.</summary>
    Redacted = 2,
}
