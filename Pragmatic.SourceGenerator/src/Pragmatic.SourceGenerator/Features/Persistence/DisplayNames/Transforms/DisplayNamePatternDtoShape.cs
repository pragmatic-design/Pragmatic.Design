using System.Collections.Generic;
using Pragmatic.SourceGenerator.Features.Traits.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;

/// <summary>The read DTO of a pattern, in one place: the template renders it and the manifest describes it.</summary>
internal static class DisplayNamePatternDtoShape
{
    /// <summary>Every member of the DTO, each read from the table's member of the same name.</summary>
    public static IReadOnlyList<TraitDtoProperty> Properties() =>
    [
        new("Guid", "Id", true),
        new("string", "EntityType", true),
        new("string?", "Category", false),
        new("string", "Language", true),
        new("string", "Parts", true),
    ];
}
