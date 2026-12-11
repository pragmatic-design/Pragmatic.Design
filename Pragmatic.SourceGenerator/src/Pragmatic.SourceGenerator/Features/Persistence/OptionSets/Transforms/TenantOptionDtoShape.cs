using System.Collections.Generic;
using Pragmatic.SourceGenerator.Features.Traits.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

/// <summary>The read DTO of an option, in one place: the template renders it and the manifest describes it.</summary>
internal static class TenantOptionDtoShape
{
    /// <summary>The label's type, as the DTO declares it.</summary>
    public const string LabelType = "global::Pragmatic.Internationalization.Types.LocalizedString";

    /// <summary>Every member of the DTO, each read from the table's member of the same name.</summary>
    public static IReadOnlyList<TraitDtoProperty> Properties() =>
    [
        new("Guid", "Id", true),
        new("string", "Set", true),
        new("string", "Key", true),
        new(LabelType, "Label", true),
        new("bool", "Active", true),
        new("int", "Order", true),
    ];
}
