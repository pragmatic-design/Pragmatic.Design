namespace Pragmatic.Audit.Engines;

/// <summary>What both engines' stores say the same way EF Core's does.</summary>
internal static class AuditStore
{
    /// <summary>Most entries a reader returns at once, so a query cannot pull the whole trail into memory: EF Core's reader's bound.</summary>
    public const int MaxLimit = 1000;

    /// <summary>Most member changes a history page holds: EF Core's history's bound.</summary>
    public const int MaxHistoryPage = 500;

    /// <summary>A stored member change as a reader of the history sees it, before the caller's permissions are applied.</summary>
    public static Pragmatic.Persistence.Auditing.AuditHistoryEntry HistoryEntry(IAuditFieldChangeRecord record) => new(
        AuditRecords.Instant(record.OccurredAt), record.Operation, record.ActorRef, record.OnBehalfOfRef, record.Member,
        (Pragmatic.Persistence.Auditing.AuditRecorded)record.Recorded, false, record.OldValue, record.NewValue);

    /// <summary>
    ///     An entry refused because its segment is sealed. Refused rather than absorbed: it would sit outside the Merkle root, and the next
    ///     verification would report it as tampering, so the failure surfaces here, where it can be understood.
    /// </summary>
    public static InvalidOperationException SealedSegment(AuditEntry entry) => new(
        $"Segment '{entry.SegmentId}' is already sealed; an entry timestamped {entry.OccurredAt:O} " +
        "cannot be appended to it. This means a write outlived the sealing grace period.");
}
