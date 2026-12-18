namespace Pragmatic.Audit;

/// <summary>
///     One member's change in a write the trail recorded, kept beside the trail rather than in it (<c>__AuditFieldChanges</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>Outside the chain, on purpose.</b> An <see cref="AuditEntry" /> never holds a value, and the sealed segments must verify for as long
///         as they are kept; values of personal data have to be erasable. So the values live here, and the entry carries only
///         <see cref="AuditEntry.ValueHash" />: the hash of this write's changes, which <see cref="ValueHash" /> repeats as the link. An erasure
///         clears <see cref="OldValue" /> and <see cref="NewValue" />; the entry, its hash and the segment it is sealed in do not move.
///     </para>
///     <para>Built by <see cref="AuditFieldChangeSet.Attach" />, which fills what it shares with its entry.</para>
/// </remarks>
public sealed class AuditFieldChange
{
    /// <summary>The change's own key.</summary>
    public Guid Id { get; set; }

    /// <summary>The <see cref="AuditEntry.ValueHash" /> of the entry this change belongs to: what joins the two.</summary>
    public byte[] ValueHash { get; set; } = [];

    /// <summary>When the write happened: the entry's instant.</summary>
    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>The tenant the write happened in, as the entry records it.</summary>
    public string? TenantId { get; set; }

    /// <summary>The entity written, as the entry names it.</summary>
    public string TargetType { get; set; } = "";

    /// <summary>The record written, as the entry keys it.</summary>
    public string TargetId { get; set; } = "";

    /// <summary>What the write was, as the entry's <see cref="AuditEntry.Operation" />.</summary>
    /// <remarks>
    ///     The entry's operation and actors are repeated here so a record's history reads from this table alone; the entry stays the copy that
    ///     proves them.
    /// </remarks>
    public string Operation { get; set; } = "";

    /// <summary>Who acted, as the entry's <see cref="AuditEntry.ActorRef" />: a pseudonym.</summary>
    public string? ActorRef { get; set; }

    /// <summary>Whose authority the actor used, as the entry's <see cref="AuditEntry.OnBehalfOfRef" />.</summary>
    public string? OnBehalfOfRef { get; set; }

    /// <summary>The member that changed.</summary>
    public string Member { get; set; } = "";

    /// <summary>What is kept of the change: 0 the values, 1 only that it changed, 2 redacted by an erasure.</summary>
    public int Recorded { get; set; }

    /// <summary>Whether the member is personal data: what an erasure redacts.</summary>
    public bool PersonalData { get; set; }

    /// <summary>The value before, in its invariant text; null when there was none or none is kept.</summary>
    public string? OldValue { get; set; }

    /// <summary>The value after, in its invariant text; null when there is none or none is kept.</summary>
    public string? NewValue { get; set; }

    /// <summary>What <see cref="Recorded" /> holds after an erasure.</summary>
    public const int Redacted = 2;

    /// <summary>
    ///     Clears the values and marks the change redacted, for an erasure of its subject: the entry it belongs to and the hash it carries do not
    ///     move.
    /// </summary>
    public void Redact()
    {
        Recorded = Redacted;
        OldValue = null;
        NewValue = null;
    }

    /// <summary>A change of <paramref name="member" />, before <see cref="AuditFieldChangeSet.Attach" /> ties it to its entry.</summary>
    public static AuditFieldChange Of(string member, int recorded, bool personalData, string? oldValue, string? newValue) => new()
    {
        Member = member,
        Recorded = recorded,
        PersonalData = personalData,
        OldValue = oldValue,
        NewValue = newValue,
    };
}
