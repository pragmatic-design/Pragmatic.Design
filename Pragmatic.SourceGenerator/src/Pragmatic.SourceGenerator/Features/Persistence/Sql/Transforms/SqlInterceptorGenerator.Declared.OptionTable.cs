using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

internal static partial class SqlInterceptorGenerator
{
    internal sealed partial class Projection
    {
        /// <summary>
        ///     A property marked <c>[OptionLabel("Member")]</c> whose label is in a table, read by a correlated subquery as EF Core reads it
        ///     through <c>OptionLabels.Table</c>: over a <c>[TenantOptions]</c> member, the boundary's option table (the row of the member's set
        ///     and key); over a foreign key to a <c>[Lookup(Label = …)]</c>, the lookup's row. A <c>LocalizedString</c> label is read in the
        ///     request's culture. The table's filters are marked like the entity's, so the plan binds the caller's tenant and a lift lifts both.
        ///     Null when the property is something else; null with <paramref name="problem" /> when the table cannot be read.
        /// </summary>
        private static string? TryOptionTableLabel(IPropertySymbol property, EntityModel entity, Func<INamedTypeSymbol, EntityModel?> entities, Compilation? compilation,
            out string? reader, out string? problem)
        {
            reader = null;
            problem = null;
            if (OptionLabelMember(property) is not { } member || OptionLabelSources.Of(entity.Type, member) is not { IsEnum: false } source)
                return null;

            if (OptionTableRow.Of(source, entity, entities, compilation, out problem) is not { } row)
                return null;

            var read = source.Localized ? row.Label.ProjectedReader(row.Label.Type) : row.Label.ProjectedReader(property.Type);
            if (read is null)
            {
                problem = $"[OptionLabel(\"{member}\")] reads its label from {source.Table}.{source.TableLabel}, which the Sql engine does not read";
                return null;
            }

            reader = source.Localized ? $"global::Pragmatic.Persistence.OptionSets.OptionLabels.Read({{r}}.IsDBNull({{i}}) ? null : {read})" : read;
            return row.Subquery(row.Label.Select("ol"));
        }
    }
}
