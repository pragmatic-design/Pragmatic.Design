using System.Text.Json;

namespace Showcase.Catalog.Properties.Mutations;

// A part of its own for the same reason as Property.CustomFields.cs: the documents variant leaves both out (PRAG3115).
public partial class UpdatePropertyMutation
{
    /// <summary>
    /// The fields to change, keyed by field id: a value sets one, <c>null</c> removes one, and a field left out keeps its value.
    /// </summary>
    public Dictionary<string, JsonElement>? CustomFields { get; init; }
}
