namespace Pragmatic.Audit.Engines;

/// <summary>A member change as each engine stores it (<see cref="Sql.AuditFieldChangeRow" />, <see cref="Documents.AuditFieldChangeDocument" />).</summary>
internal interface IAuditFieldChangeRecord
{
    Guid Id { get; set; }

    byte[] ValueHash { get; set; }

    /// <summary>When the write happened, in UTC ticks.</summary>
    long OccurredAt { get; set; }

    string? TenantId { get; set; }

    string TargetType { get; set; }

    string TargetId { get; set; }

    string Operation { get; set; }

    string? ActorRef { get; set; }

    string? OnBehalfOfRef { get; set; }

    string Member { get; set; }

    int Recorded { get; set; }

    bool PersonalData { get; set; }

    string? OldValue { get; set; }

    string? NewValue { get; set; }
}
