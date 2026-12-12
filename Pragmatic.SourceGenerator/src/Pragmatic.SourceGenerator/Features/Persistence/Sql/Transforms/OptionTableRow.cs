using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

/// <summary>
///     The row of an option's table that holds the label of what an entity's row names (#1134), as the Sql engine reads it: a correlated
///     subquery on the alias <c>ol</c>, matched on the key the entity's member holds (and the set, for a tenant's option table), under the
///     table's own filters. The projection reads its label column; a sort and a filter read one language of it.
/// </summary>
/// <param name="Label">The table's label column.</param>
/// <param name="Table">The table's name.</param>
/// <param name="Predicate">The subquery's WHERE, on the entity's row alias <c>t</c> and the table's <c>ol</c>.</param>
internal sealed record OptionTableRow(ColumnModel Label, string Table, string Predicate)
{
    /// <summary>
    ///     The row <paramref name="source" /> names, for a row of <paramref name="entity" />; null with <paramref name="problem" /> when this
    ///     compilation does not declare the table with the key and label the source reads.
    /// </summary>
    public static OptionTableRow? Of(OptionLabelSource source, EntityModel entity, Func<INamedTypeSymbol, EntityModel?> entities, Compilation? compilation, out string? problem)
    {
        problem = null;
        // A tenant's option table is generated with the boundary's shape: its symbol is of the compilation the shape was added to.
        var table = compilation?.GetTypeByMetadataName(source.Table!) is { } tableType ? entities(tableType) : null;
        var key = entity.Column(source.Member);
        var setColumn = source.Set is null ? null : table?.Column("Set");
        var keyColumn = table?.Column(source.TableKey!);
        var label = table?.Column(source.TableLabel!);
        if (table is null || key is null || (source.Set is not null && setColumn is null) || keyColumn is null || label is null)
        {
            problem = $"[OptionLabel(\"{source.Member}\")] reads its label from {source.Table}, which this compilation does not declare with a key {source.TableKey} and a label {source.TableLabel}{(source.Set is null ? "" : " in a set")}";
            return null;
        }

        // "ol", not an alias ending in t: a plan re-aliases the row by replacing t." and would rewrite it.
        var predicate = $"ol.\"{keyColumn.Column}\" = {key.Select("t")}";
        if (source.Set is not null)
            predicate = $"ol.\"{setColumn!.Column}\" = '{source.Set.Replace("'", "''")}' AND " + predicate;
        // The rows any read of the table sees: its tenant's (a marked family, which the plan binds to the caller's tenant), live ones.
        if (table.RowPredicate is { } visible)
            predicate += " AND " + visible.Replace("t.\"", "ol.\"");
        return new OptionTableRow(label, table.Table, predicate);
    }

    /// <summary>
    ///     The same row for a piece the runtime composes into a statement (a predicate's leaf, an ordering's key), which no plan reads the filter
    ///     families of: a tenant's option is the one of the entity's row's tenant (the table is unique on tenant, set and key, and the entity is a
    ///     tenant's), a lookup's row is the one the foreign key names; the table's own fixed predicate and its live rows, unmarked. Null with
    ///     <paramref name="problem" /> where the table cannot be read so.
    /// </summary>
    public static OptionTableRow? Composed(OptionLabelSource source, EntityModel entity, Func<INamedTypeSymbol, EntityModel?> entities, Compilation? compilation, out string? problem)
    {
        problem = null;
        var table = compilation?.GetTypeByMetadataName(source.Table!) is { } tableType ? entities(tableType) : null;
        var key = entity.Column(source.Member);
        var keyColumn = table?.Column(source.TableKey!);
        var label = table?.Column(source.TableLabel!);
        if (table is null || key is null || keyColumn is null || label is null)
        {
            problem = $"the label of {source.Member} is read from {source.Table}, which this compilation does not declare with a key {source.TableKey} and a label {source.TableLabel}";
            return null;
        }

        var parts = new List<string> { $"ol.\"{keyColumn.Column}\" = {key.Select("t")}" };
        if (source.Set is not null)
        {
            if (table.Column("Set") is not { } setColumn || table.Column("TenantId") is not { } optionTenant || entity.Column("TenantId") is not { } rowTenant)
            {
                problem = $"the label of {source.Member} is a tenant's option, read in the row's tenant: {source.Table} and {entity.Type.Name} need a TenantId column";
                return null;
            }

            parts.Insert(0, $"ol.\"{setColumn.Column}\" = '{source.Set.Replace("'", "''")}'");
            parts.Add($"ol.\"{optionTenant.Column}\" = {rowTenant.Select("t")}");
        }

        if (table.FixedPredicate is { } fixedPredicate)
            parts.Add(fixedPredicate.Replace("t.\"", "ol.\""));
        if (table.SoftDeleteColumn is { } deleted)
            parts.Add($"ol.\"{deleted}\" = {{bt:0}}");
        return new OptionTableRow(label, table.Table, string.Join(" AND ", parts));
    }

    /// <summary>The subquery that reads <paramref name="select" /> off the row.</summary>
    public string Subquery(string select) => $"(SELECT {select} FROM \"{Table}\" ol WHERE {Predicate})";
}
