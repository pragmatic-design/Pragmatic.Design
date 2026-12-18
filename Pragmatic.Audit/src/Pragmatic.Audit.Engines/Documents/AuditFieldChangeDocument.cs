using Pragmatic.Persistence.Documents.Attributes;
using Pragmatic.Persistence.Documents.Schema;

namespace Pragmatic.Audit.Engines.Documents;

/// <summary>
///     A member change of a write to an <c>[Audited]</c> entity on the documents engine (collection <c>__AuditFieldChanges</c>):
///     <see cref="Sql.AuditFieldChangeRow" />'s fields. Kept beside the trail, outside its chain.
/// </summary>
[Document("__AuditFieldChanges")]
public sealed partial class AuditFieldChangeDocument : IAuditFieldChangeRecord
{
    /// <summary>The collection in a boundary's <c>{Boundary}DocSchema</c>, with the index a record's history reads, named as EF Core's.</summary>
    public static readonly DocCollectionSchema Schema = new("__AuditFieldChanges", "/id",
    [
        new DocIndex("IX___AuditFieldChanges_TargetType_TargetId_OccurredAt", ["TargetType", "TargetId", "OccurredAt"]),
    ], []);

    [Key]
    public Guid Id { get; set; }

    /// <summary>The entry's value hash, in Base64: the documents engine stores no byte array.</summary>
    public string ValueHash { get; set; } = "";

    byte[] IAuditFieldChangeRecord.ValueHash
    {
        get => Convert.FromBase64String(ValueHash);
        set => ValueHash = Convert.ToBase64String(value);
    }

    /// <summary>When the write happened, in UTC ticks.</summary>
    public long OccurredAt { get; set; }

    public string? TenantId { get; set; }

    public string TargetType { get; set; } = "";

    public string TargetId { get; set; } = "";

    public string Operation { get; set; } = "";

    public string? ActorRef { get; set; }

    public string? OnBehalfOfRef { get; set; }

    public string Member { get; set; } = "";

    /// <summary>0 the values, 1 only that it changed, 2 redacted by an erasure.</summary>
    public int Recorded { get; set; }

    public bool PersonalData { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }
}
