using System.Collections.Immutable;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

internal static partial class SchemaMetadataTransform
{
    /// <summary>
    ///     Points each <c>ToLogicKey</c> relation's foreign key at the target's logic key column, and makes that column an alternate key.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Done once every table exists, because each answer belongs to the other entity: the column the key refers to, and its type, are
    ///         the target's, and whether the target's logic key index can stay filtered depends on whether a relation somewhere refers to it.
    ///     </para>
    ///     <para>
    ///         The foreign key column takes the referenced column's type, length included: on SQL Server a key over a column of another
    ///         length, or over an <c>nvarchar(max)</c>, cannot be created. The logic key index loses its live-rows filter: a database
    ///         refers to a key unique for every row, so a code a row still refers to stays taken when its owner is soft-deleted.
    ///     </para>
    /// </remarks>
    private static List<TableSchemaModel> WithLogicKeyTargets(List<TableSchemaModel> tables, List<EntityMetadataModel> entities, EntityTables names)
    {
        var byName = entities.ToDictionary(e => e.FullTypeName, StringComparer.Ordinal);
        foreach (var entity in entities)
        {
            foreach (var nav in entity.Navigations)
            {
                if (nav.PrincipalKeyProperty is not { } principalKey || !CarriesForeignKey(nav) || nav.IsCrossBoundary(entity.BoundaryTypeFullName))
                    continue;
                if (nav.TargetFullTypeName is null || !byName.TryGetValue(nav.TargetFullTypeName, out var target))
                    continue;

                var referencedTable = names.Of(target.FullTypeName, target.TypeName);
                var referencedColumn = target.Properties.FirstOrDefault(p => p.Name == principalKey)?.StoredName ?? principalKey;
                var dependentTable = names.Of(entity.FullTypeName, entity.TypeName);
                var principal = tables.FindIndex(t => t.TableName == referencedTable);
                var dependent = tables.FindIndex(t => t.TableName == dependentTable);
                if (principal < 0 || dependent < 0)
                    continue;

                var principalType = tables[principal].Columns.FirstOrDefault(c => c.Name == referencedColumn)?.SqlType;
                tables[principal] = AsAlternateKey(tables[principal], referencedColumn);
                tables[dependent] = ReferringTo(tables[dependent], nav.ForeignKeyProperty!, referencedColumn, principalType);
            }
        }

        return tables;
    }

    /// <summary><paramref name="table" /> with <paramref name="column" />'s unique index holding for every row: unfiltered, or added.</summary>
    private static TableSchemaModel AsAlternateKey(TableSchemaModel table, string column)
    {
        var indexes = table.Indexes.AsImmutableArray().ToList();
        var unique = indexes.FindIndex(i => i.IsUnique && i.Columns.Count == 1 && i.Columns[0] == column);
        if (unique >= 0)
            indexes[unique] = indexes[unique] with { Filter = null };
        else
            indexes.Add(new IndexSchemaModel($"IX_{table.TableName}_{column}", new[] { column }.ToImmutableArray(), IsUnique: true));

        return table with { Indexes = indexes.ToImmutableArray() };
    }

    /// <summary><paramref name="table" /> with its foreign key on <paramref name="column" /> referring to <paramref name="referencedColumn" />, typed as it.</summary>
    private static TableSchemaModel ReferringTo(TableSchemaModel table, string column, string referencedColumn, string? referencedType)
    {
        var foreignKeys = table.ForeignKeys.AsImmutableArray()
            .Select(f => f.Column == column ? f with { ReferencedColumn = referencedColumn } : f)
            .ToImmutableArray();
        var columns = table.Columns.AsImmutableArray()
            .Select(c => c.Name == column && referencedType is not null ? c with { SqlType = referencedType } : c)
            .ToImmutableArray();
        return table with { Columns = columns, ForeignKeys = foreignKeys };
    }
}
