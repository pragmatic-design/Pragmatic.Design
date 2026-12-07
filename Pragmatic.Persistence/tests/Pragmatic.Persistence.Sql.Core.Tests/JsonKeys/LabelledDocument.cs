namespace Pragmatic.Persistence.Sql.Core.Tests.JsonKeys;

/// <summary>The workload's Documents table with its JSON column read as a dictionary of text: the shape of a column of custom field values.</summary>
[Entity]
[Table("Documents")]
public sealed class LabelledDocument : ISqlEntity
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    [Convert<SqlJson<Dictionary<string, string>, LabelsJsonContext>>]
    [Column("Spec", Cast = "jsonb")]
    public Dictionary<string, string> Spec { get; set; } = [];
}
