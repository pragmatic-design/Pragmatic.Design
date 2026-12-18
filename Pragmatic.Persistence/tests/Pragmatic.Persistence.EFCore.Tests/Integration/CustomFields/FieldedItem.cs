using Pragmatic.Persistence.CustomFields;

namespace Pragmatic.Persistence.EFCore.Tests.Integration.CustomFields;

/// <summary>
///     A row carrying custom fields as one JSON column, mapped as <c>[HasCustomFields]</c> (#1135) maps it: the values behind their converter.
/// </summary>
public sealed class FieldedItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "";

    /// <summary>The values, keyed by the field's id: <c>{"color":"red","weight":9}</c>. Empty when the row has none.</summary>
    public CustomFieldValues Fields { get; set; } = new();
}
