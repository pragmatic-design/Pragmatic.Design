namespace Pragmatic.Persistence.Entity;

/// <summary>
///     How the history of an <c>[Audited]</c> entity records one member: its values (<see cref="AuditValue.Full" />, the default without the
///     attribute), only that it changed (<see cref="AuditValue.ChangedOnly" />), or nothing (<see cref="AuditValue.Omitted" />), and who may read
///     its values.
/// </summary>
/// <remarks>
///     <para>
///         The history keeps the members the entity declares: scalar values, a reference's key included. A navigation, a collection, an owned
///         value and the members a trait adds are not recorded.
///     </para>
///     <para>
///         A member marked <c>[PersonalData]</c> is recorded like any other, and an erasure of its subject replaces its values in the history with
///         a placeholder, as it does in the row.
///     </para>
/// </remarks>
/// <example>
///     <code>
/// [Entity, Audited]
/// public partial class Invoice : IEntity
/// {
///     public DateOnly DueOn { get; private set; }                           // old and new value
///
///     [AuditHistory(ReadPermission = "invoices.amounts.read")]
///     public decimal Total { get; private set; }                            // values only for those allowed
///
///     [AuditHistory(AuditValue.ChangedOnly)]
///     public string InternalNote { get; private set; } = "";                // "changed", never the text
///
///     [AuditHistory(AuditValue.Omitted)]
///     public int PrintCount { get; private set; }                           // not in the history
/// }
///     </code>
/// </example>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
public sealed class AuditHistoryAttribute(AuditValue value = AuditValue.Full) : Attribute
{
    /// <summary>What the history keeps of the member's change.</summary>
    public AuditValue Value { get; } = value;

    /// <summary>
    ///     The permission a reader of the history needs to see the member's values; without it the reader sees that the member changed. Null:
    ///     whoever may read the history sees them.
    /// </summary>
    public string? ReadPermission { get; init; }
}
