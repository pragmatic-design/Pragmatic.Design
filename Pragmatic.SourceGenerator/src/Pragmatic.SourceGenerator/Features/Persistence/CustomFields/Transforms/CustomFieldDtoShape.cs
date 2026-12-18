using System.Collections.Generic;
using Pragmatic.SourceGenerator.Features.Traits.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Transforms;

/// <summary>The read DTO of a definition, in one place: the template renders it and the manifest describes it.</summary>
internal static class CustomFieldDtoShape
{
    /// <summary>The label's type, as the DTO and the actions declare it.</summary>
    public const string LabelType = "global::Pragmatic.Internationalization.Types.LocalizedString";

    /// <summary>The kind's type.</summary>
    public const string KindType = "global::Pragmatic.Persistence.CustomFields.CustomFieldKind";

    /// <summary>A choice's own options.</summary>
    public const string OptionsType = "global::Pragmatic.Persistence.CustomFields.CustomFieldOptions";

    /// <summary>Every member of the DTO, each read from the table's member of the same name.</summary>
    public static IReadOnlyList<TraitDtoProperty> Properties() =>
    [
        new("Guid", "Id", true),
        new("string", "EntityType", true),
        new("string", "FieldId", true),
        new(KindType, "Kind", true, IsEnum: true),
        new(LabelType, "Label", true),
        new("bool", "Required", true),
        new(OptionsType, "Options", true),
        new("string?", "OptionSet", false),
        new("int", "Order", true),
        new("string?", "ReadPermission", false),
        new("string?", "WritePermission", false),
    ];
}
