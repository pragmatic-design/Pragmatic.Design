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
        var set = member is null ? null : OptionSetNaming.ClassOf(member.Type);
        var tenantSet = member is null || set is not null ? null : TenantOptionReader.SetOf(member);
        // A foreign key to a [Lookup(Label = …)]: a [Relation] generates it, so it is read from the declaration, not from the members.
        var lookup = set is not null || tenantSet is not null || memberName is null ? null : LookupLabelReader.For(sourceSymbol, memberName);
        var resolved = set is not null || tenantSet is not null || lookup is not null;

        var table = tenantSet is not null
            ? "global::" + TenantOptionReader.TableOf(sourceSymbol).FullTypeName
            : lookup?.Lookup.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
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
            SourceIsEnum = set is not null,
            OptionLabelSet = set,
            OptionLabelTable = table,
            OptionLabelTableSet = tenantSet is null ? null : SymbolDisplay.FormatLiteral(tenantSet, quote: true),
            // A lookup row is named by its persistence key, the column a [Relation]'s foreign key refers to.
            OptionLabelTableKey = tenantSet is not null ? "Key" : lookup is not null ? "PersistenceId" : null,
            OptionLabelTableLabel = tenantSet is not null ? "Label" : lookup?.Member,
            OptionLabelTableLocalized = tenantSet is not null || lookup is { IsLocalized: true },
            IsSqlTranslatable = false,
        };
    }
}
