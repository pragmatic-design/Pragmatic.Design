using System.Text.Json;

namespace Showcase.Catalog.Properties.Mutations;

// A part of its own, as Property.CustomFields.cs is: the custom fields feature in one place.
public partial class CreatePropertyMutation
{
    /// <summary>
    /// The tenant's own fields, keyed by field id: <c>{ "floor": 3, "wing": "east" }</c>. The generated mapping writes them, and the save judges
    /// them against the catalog's definitions.
    /// </summary>
    public Dictionary<string, JsonElement>? CustomFields { get; init; }
}
