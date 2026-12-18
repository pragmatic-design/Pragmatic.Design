using System.Text.Json;

namespace Showcase.Catalog.Properties.Mutations;

// A part of its own for the same reason as Property.CustomFields.cs: the documents variant leaves both out (PRAG3115).
public partial class CreatePropertyMutation
{
    /// <summary>
    /// The tenant's own fields, keyed by field id: <c>{ "floor": 3, "wing": "east" }</c>. The generated mapping writes them, and the save judges
    /// them against the catalog's definitions.
    /// </summary>
    public Dictionary<string, JsonElement>? CustomFields { get; init; }
}
