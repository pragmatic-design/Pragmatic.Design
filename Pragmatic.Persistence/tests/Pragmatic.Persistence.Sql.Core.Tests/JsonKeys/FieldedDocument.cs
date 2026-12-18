using System.Text.Json;

namespace Pragmatic.Persistence.Sql.Core.Tests.JsonKeys;

/// <summary>The workload's Documents table with its JSON column read as values keyed by id: the shape of a <c>[HasCustomFields]</c> column.</summary>
[Entity]
[Table("Documents")]
public sealed class FieldedDocument : ISqlEntity
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    [Convert<SqlJson<Dictionary<string, JsonElement>, FieldsJsonContext>>]
    [Column("Spec", Cast = "jsonb")]
    public Dictionary<string, JsonElement> Spec { get; set; } = [];
}
