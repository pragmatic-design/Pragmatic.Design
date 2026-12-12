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
            if (OptionLabelMember(property) is not { } member)
                return null;

            EntityModel? table;
            string tableName, keyName, labelName;
            string? set = null;
            var localized = true;
            if (PropertyOf(entity.Type, member) is { } memberSymbol && TenantOptionReader.SetOf(memberSymbol) is { } tenantSet)
            {
                // The table is generated with the boundary's shape: its symbol is of the compilation the shape was added to.
                tableName = TenantOptionReader.TableOf(entity.Type).FullTypeName;
                table = compilation?.GetTypeByMetadataName(tableName) is { } tableType ? entities(tableType) : null;
                (set, keyName, labelName) = (tenantSet, "Key", "Label");
            }
            else if (LookupLabelReader.For(entity.Type, member) is { } lookup)
            {
                tableName = lookup.Lookup.ToDisplayString();
                table = entities(lookup.Lookup);
                (keyName, labelName, localized) = ("PersistenceId", lookup.Member, lookup.IsLocalized); // the key a [Relation]'s foreign key refers to
            }
            else
            {
                return null;
            }

            var key = entity.Column(member);
            var setColumn = set is null ? null : table?.Column("Set");
            var keyColumn = table?.Column(keyName);
            var label = table?.Column(labelName);
            var read = label is null ? null : localized ? label.ProjectedReader(label.Type) : label.ProjectedReader(property.Type);
            if (table is null || key is null || (set is not null && setColumn is null) || keyColumn is null || label is null || read is null)
            {
                problem = $"[OptionLabel(\"{member}\")] reads its label from {tableName}, which this compilation does not declare with a key {keyName} and a label {labelName}{(set is null ? "" : " in a set")}";
                return null;
            }

            // "ol", not an alias ending in t: a plan re-aliases the row by replacing t." and would rewrite it.
            var predicate = $"ol.\"{keyColumn.Column}\" = {key.Select("t")}";
            if (set is not null)
                predicate = $"ol.\"{setColumn!.Column}\" = '{set.Replace("'", "''")}' AND " + predicate;
            // The rows any read of the table sees: its tenant's (a marked family, which the plan binds to the caller's tenant), live ones.
            if (table.RowPredicate is { } visible)
                predicate += " AND " + visible.Replace("t.\"", "ol.\"");

            reader = localized ? $"global::Pragmatic.Persistence.OptionSets.OptionLabels.Read({{r}}.IsDBNull({{i}}) ? null : {read})" : read;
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
