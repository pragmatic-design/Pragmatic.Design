using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

internal static partial class SqlInterceptorGenerator
{
    internal sealed partial class Projection
    {
        private const string Invariant = "global::System.Globalization.CultureInfo.InvariantCulture";

        /// <summary>
        ///     A member the mapping converts (#563), as the documents engine reads one (#537): the column read with its own type, then what the
        ///     generated mapping applies to it after the read: the <c>[MapConverter&lt;T&gt;]</c>'s <c>Convert</c>, or
        ///     <c>ToString(Format, InvariantCulture)</c> for a <c>[MapProperty(Format = …)]</c>. Null when the member has neither; empty, with
        ///     <paramref name="problem" />, when it has one the projection cannot apply.
        /// </summary>
        /// <remarks>Read with the DTO property's type instead, the column of a date or an amount came back raw, or failed: PostgreSQL refuses to read a timestamp as text.</remarks>
        private static string? Converted(IPropertySymbol property, AttributeData? map, ColumnModel source, out string? problem)
        {
            problem = null;
            if (OptionLabelMember(property) is { } member)
                return OptionLabel(member, source, out problem);

            // A translated column read as a string: its text in the caller's content language (#1141), as the mapping reads it. Left to the
            // assignment, the implicit conversion would read the interface language.
            if (property.Type.SpecialType == SpecialType.System_String && Core.LocalizedStringType.Matches(source.Type.ToDisplayString())
                && source.ProjectedReader(source.Type) is { } localized)
                return source.Type.NullableAnnotation == NullableAnnotation.Annotated ? $"({localized})?.Content" : $"({localized}).Content";

            var converter = property.GetAttributes()
                .FirstOrDefault(a => a.AttributeClass is { Name: "MapConverterAttribute", IsGenericType: true, TypeArguments.Length: 1 })?.AttributeClass!.TypeArguments[0];
            var format = map?.NamedArguments.FirstOrDefault(n => n.Key == "Format").Value.Value as string;
            if (converter is null && format is null)
                return null;

            var read = source.ProjectedReader(source.Type);
            if (read is null)
            {
                problem = $"{property.Name} converts {source.Property}, of type {source.Type.ToDisplayString()}, which is not read";
                return "";
            }

            if (converter is not null)
                return $"new {converter.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}().Convert({read})";

            if (source.Type.NullableAnnotation == NullableAnnotation.Annotated || source.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
            {
                problem = $"{property.Name} formats {source.Property}, which may be null: the projection formats a value that is always there";
                return "";
            }

            if (!source.Type.AllInterfaces.Any(i => i.ToDisplayString() == "System.IFormattable"))
            {
                problem = $"{property.Name} formats {source.Property}, of type {source.Type.ToDisplayString()}, which is not IFormattable";
                return "";
            }

            return $"({read}).ToString({SymbolDisplay.FormatLiteral(format!, quote: true)}, {Invariant})";
        }

        /// <summary>The member a property marked <c>[OptionLabel("Member")]</c> names; null for any other property.</summary>
        private static string? OptionLabelMember(IPropertySymbol property)
            => property.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "Pragmatic.Persistence.OptionSets.OptionLabelAttribute")
                is { ConstructorArguments.Length: 1 } attribute
                ? attribute.ConstructorArguments[0].Value as string
                : null;

        /// <summary>
        ///     The label of the option the column holds, in the request's culture, as the mapping's <c>FromEntity</c> computes it: the column
        ///     read as its option, then <c>{Enum}Options.Label(…).Value</c>. Empty, with <paramref name="problem" />, for a member that is not
        ///     an option.
        /// </summary>
        private static string OptionLabel(string member, ColumnModel source, out string? problem)
        {
            problem = null;
            var set = Features.Persistence.OptionSets.OptionSetNaming.ClassOf(source.Type);
            var read = set is null ? null : source.ProjectedReader(source.Type);
            if (set is null || read is null)
            {
                problem = $"[OptionLabel(\"{member}\")] names {source.Property}, of type {source.Type.ToDisplayString()}, which is not an enum marked [OptionSet], a member marked [TenantOptions], or a foreign key to a [Lookup] that names its Label";
                return "";
            }

            // An empty column is tested first. The column's reader answers `? null : option`, which has a type only where one is given:
            // the cast to the nullable option gives it, and GetValueOrDefault reads it where the test above already excluded null.
            return source.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T }
                ? $"({{r}}.IsDBNull({{i}}) ? null : {set}.Label((({source.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})({read})).GetValueOrDefault()).Value)"
                : $"{set}.Label({read}).Value";
        }
    }
}
