using Pragmatic.Persistence.Sql.Attributes;

namespace Pragmatic.Audit.Engines.Sql;

/// <summary>
///     A member change of a write to an <c>[Audited]</c> entity on the Sql engine (<c>__AuditFieldChanges</c>): EF Core's table, column for
///     column, its instant in UTC ticks. Kept beside the trail, outside its chain.
/// </summary>
[Entity]
[Table("__AuditFieldChanges")]
public sealed class AuditFieldChangeRow : IAuditFieldChangeRecord
{
    [Key]
    public Guid Id { get; set; }

    /// <summary>The entry's value hash: what joins the change to the entry of its write.</summary>
    [MaxLength(32)]
    public byte[] ValueHash { get; set; } = [];

    /// <summary>When the write happened, in UTC ticks.</summary>
    public long OccurredAt { get; set; }

    [MaxLength(128)]
    public string? TenantId { get; set; }

    [MaxLength(256)]
    public string TargetType { get; set; } = "";

    [MaxLength(128)]
    public string TargetId { get; set; } = "";

    [MaxLength(128)]
    public string Operation { get; set; } = "";

    [MaxLength(128)]
    public string? ActorRef { get; set; }

    [MaxLength(128)]
    public string? OnBehalfOfRef { get; set; }

    [MaxLength(128)]
    public string Member { get; set; } = "";

    /// <summary>0 the values, 1 only that it changed, 2 redacted by an erasure.</summary>
    public int Recorded { get; set; }

    public bool PersonalData { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }
}
