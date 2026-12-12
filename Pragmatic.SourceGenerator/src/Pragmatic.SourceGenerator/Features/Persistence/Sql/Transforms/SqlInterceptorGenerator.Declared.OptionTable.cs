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
        ///     A property marked <c>[OptionLabel("Member")]</c> over a <c>[TenantOptions]</c> member: the label of the tenant's option, read by a
        ///     correlated subquery on the boundary's option table (the row of the member's set and key), as EF Core reads it through
        ///     <c>OptionLabels.Table</c>; then read in the request's culture. The table's filters are marked like the entity's, so the plan binds
        ///     the caller's tenant and a lift lifts both. Null when the property is something else; null with
        ///     <paramref name="problem" /> when the table cannot be read.
        /// </summary>
        private static string? TryOptionTableLabel(IPropertySymbol property, EntityModel entity, Func<INamedTypeSymbol, EntityModel?> entities, Compilation? compilation,
            out string? reader, out string? problem)
        {
            reader = null;
            problem = null;
            if (OptionLabelMember(property) is not { } member || PropertyOf(entity.Type, member) is not { } memberSymbol
                || TenantOptionReader.SetOf(memberSymbol) is not { } set)
                return null;

            // The table is generated with the boundary's shape: its symbol is of the compilation the shape was added to.
            var tableName = TenantOptionReader.TableOf(entity.Type).FullTypeName;
            var table = compilation?.GetTypeByMetadataName(tableName) is { } tableType ? entities(tableType) : null;
            var key = entity.Column(member);
            var setColumn = table?.Column("Set");
            var keyColumn = table?.Column("Key");
            var label = table?.Column("Label");
            var read = label?.ProjectedReader(label.Type);
            if (table is null || key is null || setColumn is null || keyColumn is null || label is null || read is null)
            {
                problem = $"[OptionLabel(\"{member}\")] reads the label of a [TenantOptions] member from the option table {tableName}, which this compilation does not declare with a set, a key and a label";
                return null;
            }

            // "ol", not an alias ending in t: a plan re-aliases the row by replacing t." and would rewrite it.
            var predicate = $"ol.\"{setColumn.Column}\" = '{set.Replace("'", "''")}' AND ol.\"{keyColumn.Column}\" = {key.Select("t")}";
            // The rows any read of the table sees: its tenant's (a marked family, which the plan binds to the caller's tenant), live ones.
            if (table.RowPredicate is { } visible)
                predicate += " AND " + visible.Replace("t.\"", "ol.\"");

            reader = $"global::Pragmatic.Persistence.OptionSets.OptionLabels.Read({{r}}.IsDBNull({{i}}) ? null : {read})";
            return $"(SELECT {label.Select("ol")} FROM \"{table.Table}\" ol WHERE {predicate})";
        }

        /// <summary>The entity's property of that name, declared on it or inherited.</summary>
        private static IPropertySymbol? PropertyOf(INamedTypeSymbol type, string name)
        {
            for (var current = type; current is not null; current = current.BaseType)
            {
                if (current.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault() is { } property)
                    return property;
            }

            return null;
        }
    }
}
