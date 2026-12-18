namespace Pragmatic.Persistence.Entity;

/// <summary>What the history of an <c>[Audited]</c> entity keeps of one member's change (<see cref="AuditHistoryAttribute" />).</summary>
public enum AuditValue
{
    /// <summary>The old and the new value: the default of every member the history reads.</summary>
    Full = 0,

    /// <summary>That the member changed, without its values: a member whose values do not belong in a long-kept record.</summary>
    ChangedOnly = 1,

    /// <summary>Left out of the history: a change to it alone records no member.</summary>
    Omitted = 2,
}
