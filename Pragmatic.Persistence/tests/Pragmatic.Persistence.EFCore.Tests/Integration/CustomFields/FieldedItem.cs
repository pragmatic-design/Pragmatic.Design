namespace Pragmatic.Persistence.EFCore.Tests.Integration.CustomFields;

/// <summary>
///     A row carrying custom fields as one JSON column, written by hand: what <c>[HasCustomFields]</c> (#1135) will generate, measured
///     before it is built.
/// </summary>
public sealed class FieldedItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "";

    /// <summary>The values, keyed by the field's id: <c>{"color":"red","weight":9}</c>. Null when the row has none.</summary>
    public string? Fields { get; set; }
}
