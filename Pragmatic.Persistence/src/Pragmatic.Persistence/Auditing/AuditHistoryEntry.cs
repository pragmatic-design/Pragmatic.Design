namespace Pragmatic.Persistence.Auditing;

/// <summary>One member's change in a record's history, as a reader sees it.</summary>
/// <param name="OccurredAt">When the write happened.</param>
/// <param name="Operation">What the write was: <c>Data.EntityCreated</c>, <c>Data.EntityUpdated</c>, <c>Data.EntityDeleted</c>, <c>Data.EntityRestored</c>.</param>
/// <param name="ActorRef">Who acted, as the trail records them: a pseudonym.</param>
/// <param name="OnBehalfOfRef">Whose authority the actor used, when a call was delegated.</param>
/// <param name="Member">The member that changed.</param>
/// <param name="Recorded">What the history holds of the change.</param>
/// <param name="ValuesHidden">
///     Whether the reader is not allowed the member's values (its <c>ReadPermission</c>): the change is shown, its values are not.
/// </param>
/// <param name="OldValue">The value before, in its invariant text; null when there was none or it is not shown.</param>
/// <param name="NewValue">The value after, in its invariant text; null when there is none or it is not shown.</param>
public sealed record AuditHistoryEntry(
    DateTimeOffset OccurredAt,
    string Operation,
    string? ActorRef,
    string? OnBehalfOfRef,
    string Member,
    AuditRecorded Recorded,
    bool ValuesHidden,
    string? OldValue,
    string? NewValue);
