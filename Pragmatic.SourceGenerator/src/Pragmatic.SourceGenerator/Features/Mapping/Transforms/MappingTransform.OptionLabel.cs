using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Pragmatic.SourceGenerator.Features.Mapping.Analysis;
using Pragmatic.SourceGenerator.Features.Mapping.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

namespace Pragmatic.SourceGenerator.Features.Mapping.Transforms;

internal static partial class MappingTransform
{
    private const string OptionLabelAttribute = "Pragmatic.Persistence.OptionSets.OptionLabelAttribute";

    /// <summary>
    ///     A property marked <c>[OptionLabel("Member")]</c>: the label of the option the source's member holds. Null when the property is not
    ///     marked; a mapping with no resolution when the member is not an option member of the source, which PRAG0303 then reports.
    /// </summary>
    /// <remarks>
    ///     An option set's label is read after the row, as a <c>LocalizedString</c> read as a <c>string</c> is: written into the generated
    ///     <c>{Enum}Options</c> from the translation files, its <c>.Value</c> is the request's culture with its fallback chain. A tenant's
    ///     option (<c>[TenantOptions]</c>) has its label in the boundary's option table, and a foreign key to a <c>[Lookup(Label = …)]</c> in the
    ///     lookup's row: the projection reads either by a subquery, and <c>FromEntity</c>, with no database to ask, does not read it.
    /// </remarks>
    private static PropertyMappingModel? OptionLabelMapping(IPropertySymbol targetProp, INamedTypeSymbol sourceSymbol, ImmutableArray<IPropertySymbol> sourceProperties)
    {
        var attribute = targetProp.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == OptionLabelAttribute);
        if (attribute is null)
            return null;

        var memberName = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as string : null;
        var member = sourceProperties.FirstOrDefault(p => string.Equals(p.Name, memberName, StringComparison.Ordinal));
        var source = memberName is null ? null : OptionLabelSources.Of(sourceSymbol, memberName);
        var resolved = source is not null;
        var table = source is { IsEnum: false } ? "global::" + source.Table : null;
        return new PropertyMappingModel
        {
            Location = PropertyLocation(targetProp),
            PropertyName = targetProp.Name,
            PropertyType = targetProp.Type.ToDisplayString(),
            IsNullable = targetProp.Type.NullableAnnotation == NullableAnnotation.Annotated,
            IsRequired = targetProp.IsRequired,
            IsInitOnly = PropertyAnalyzer.IsInitOnly(targetProp),
            Resolution = resolved ? MappingResolution.Explicit : MappingResolution.None,
            SourceExpression = resolved ? $"entity.{memberName}" : null,
            SourcePropertyType = member?.Type.ToDisplayString(),
            SourceIsNullable = member?.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T },
            SourceIsEnum = source is { IsEnum: true },
            OptionLabelSet = source?.OptionsClass,
            OptionLabelTable = table,
            OptionLabelTableSet = source?.Set is { } set ? SymbolDisplay.FormatLiteral(set, quote: true) : null,
            OptionLabelTableKey = source?.TableKey,
            OptionLabelTableLabel = source?.TableLabel,
            OptionLabelTableLocalized = source is { Localized: true },
            IsSqlTranslatable = false,
        };
    }
}
