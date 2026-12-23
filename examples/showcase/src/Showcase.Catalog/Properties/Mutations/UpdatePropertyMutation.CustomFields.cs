using System.Text.Json;

namespace Showcase.Catalog.Properties.Mutations;

// A part of its own, as Property.CustomFields.cs is: the custom fields feature in one place.
public partial class UpdatePropertyMutation
{
    /// <summary>
    /// The fields to change, keyed by field id: a value sets one, <c>null</c> removes one, and a field left out keeps its value.
    /// </summary>
    public Dictionary<string, JsonElement>? CustomFields { get; init; }
}
