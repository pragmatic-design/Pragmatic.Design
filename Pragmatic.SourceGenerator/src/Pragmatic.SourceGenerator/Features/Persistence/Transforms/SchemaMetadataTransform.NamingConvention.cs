using System.Collections.Immutable;
using Pragmatic.Contracts;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

internal static partial class SchemaMetadataTransform
{
    /// <summary>
    ///     The application's tables under <c>PragmaticNamingConvention</c> = <c>SnakeCase</c>: every table and column name derived from a type
    ///     or a member in snake_case, every name <c>[Table]</c> or <c>[Column]</c> declares as written.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Applied once to the finished tables rather than at each place a name is built: a column comes from a property, a trait, a
    ///         relation's key, an owned type or a value object, and a convention threaded through each of those is one a new source of
    ///         columns can forget. What EF Core is told is renamed the same way, by the same rule (<c>SnakeCaseModelNames.Apply</c>).
    ///     </para>
    ///     <para>
    ///         A constraint's name is recomposed from the names its table and columns now have, keeping EF Core's prefix:
    ///         <c>IX_shipments_order_line_id</c>. That is the name EF Core derives for the same index, and the unique-violation classifier
    ///         finds an index by the table and the columns its name contains, so a name left in the old spelling would be one it cannot
    ///         read.
    ///     </para>
    ///     <para>
    ///         An index filter and a check constraint name their columns in SQL; a renamed column is renamed there too.
    ///     </para>
    ///     <para>
    ///         An imported package's entity keeps its table and its columns: the package's rows name them on the other engines, compiled
    ///         without the convention.
    ///     </para>
    /// </remarks>
    private static List<TableSchemaModel> WithSnakeCaseNames(List<TableSchemaModel> tables, List<EntityMetadataModel> entities)
    {
        var byType = new Dictionary<string, EntityMetadataModel>(StringComparer.Ordinal);
        foreach (var entity in entities)
            byType[entity.FullTypeName] = entity;

        var declaredJoinTables = new HashSet<string>(
            entities.SelectMany(e => e.Navigations).Where(n => !string.IsNullOrEmpty(n.JoinTable)).Select(n => n.JoinTable!),
            StringComparer.OrdinalIgnoreCase);

        var tableNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var columnNames = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        foreach (var table in tables)
        {
            var entity = table.EntityTypeName is { } type && byType.TryGetValue(type, out var found) ? found : null;
            if (entity is { IsFromImportedPackage: true })
            {
                tableNames[table.TableName] = table.TableName;
                columnNames[table.TableName] = table.Columns.AsImmutableArray().ToDictionary(c => c.Name, c => c.Name, StringComparer.Ordinal);
                continue;
            }

            var tableDeclared = entity is not null ? entity.CustomTableName is not null : declaredJoinTables.Contains(table.TableName);
            tableNames[table.TableName] = tableDeclared ? table.TableName : SnakeCaseNames.Of(table.TableName);

            var declared = DeclaredColumns(entity);
            var columns = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var column in table.Columns.AsImmutableArray())
                columns[column.Name] = declared.Contains(column.Name) ? column.Name : SnakeCaseNames.Of(column.Name);
            columnNames[table.TableName] = columns;
        }

        return tables.Select(table => Renamed(table, tableNames, columnNames)).ToList();
    }

    /// <summary>The column names an entity declares: a <c>[Column]</c> property's, and a TPH discriminator its hierarchy names.</summary>
    private static HashSet<string> DeclaredColumns(EntityMetadataModel? entity)
    {
        var declared = new HashSet<string>(StringComparer.Ordinal);
        if (entity is null)
            return declared;

        foreach (var property in entity.Properties)
        {
            if (property.ColumnName is { } name)
                declared.Add(name);
        }

        if (entity.InheritanceStrategy == "TPH" && entity.DiscriminatorColumn is { } discriminator)
            declared.Add(discriminator);

        return declared;
    }

    private static TableSchemaModel Renamed(
        TableSchemaModel table,
        Dictionary<string, string> tableNames,
        Dictionary<string, Dictionary<string, string>> columnNames)
    {
        var oldTable = table.TableName;
        var newTable = tableNames[oldTable];
        var columns = columnNames[oldTable];
        string Column(string name) => columns.TryGetValue(name, out var to) ? to : name;

        var renamedColumns = table.Columns.AsImmutableArray()
            .Select(c => c with
            {
                Name = Column(c.Name),
                // The column it was renamed from was named under the same convention, unless it was declared.
                RenamedFrom = c.RenamedFrom is { } from && columns[c.Name] != c.Name ? SnakeCaseNames.Of(from) : c.RenamedFrom,
            })
            .ToImmutableArray();

        var indexes = table.Indexes.AsImmutableArray()
            .Select(index =>
            {
                var oldColumns = index.Columns.AsImmutableArray();
                var newColumns = oldColumns.Select(Column).ToImmutableArray();
                return index with
                {
                    Name = RenamedConstraint(index.Name, oldTable, newTable, string.Join("_", oldColumns), string.Join("_", newColumns)),
                    Columns = newColumns,
                    Filter = index.Filter is { } filter ? SnakeCaseNames.RenameQuoted(filter, columns) : null,
                };
            })
            .ToImmutableArray();

        var foreignKeys = table.ForeignKeys.AsImmutableArray()
            .Select(key =>
            {
                var referencedTable = tableNames.TryGetValue(key.ReferencedTable, out var renamedTable) ? renamedTable : key.ReferencedTable;
                var referencedColumn = columnNames.TryGetValue(key.ReferencedTable, out var referenced)
                                       && referenced.TryGetValue(key.ReferencedColumn, out var renamedColumn)
                    ? renamedColumn
                    : key.ReferencedColumn;
                return key with
                {
                    Name = RenamedConstraint(key.Name, oldTable, newTable, key.Column + "_" + key.ReferencedTable,
                        Column(key.Column) + "_" + referencedTable),
                    Column = Column(key.Column),
                    ReferencedTable = referencedTable,
                    ReferencedColumn = referencedColumn,
                };
            })
            .ToImmutableArray();

        EquatableArray<CheckConstraintSchemaModel> checks = table.CheckConstraints.IsDefaultOrEmpty
            ? table.CheckConstraints
            : table.CheckConstraints.AsImmutableArray()
                .Select(check => check with
                {
                    Name = RenamedConstraint(check.Name, oldTable, newTable, "", ""),
                    Expression = SnakeCaseNames.RenameQuoted(check.Expression, columns),
                })
                .ToImmutableArray();

        return table with
        {
            TableName = newTable,
            Columns = renamedColumns,
            Indexes = indexes,
            ForeignKeys = foreignKeys,
            CheckConstraints = checks,
        };
    }

    /// <summary>
    ///     A constraint's name, <c>{Prefix}_{table}_{what}{rest}</c>, with the table and <paramref name="oldWhat" /> replaced by their new
    ///     names; a name of any other shape is left as it is.
    /// </summary>
    private static string RenamedConstraint(string name, string oldTable, string newTable, string oldWhat, string newWhat)
    {
        var separator = name.IndexOf('_');
        if (separator <= 0)
            return name;

        var prefix = name.Substring(0, separator);
        var head = oldWhat.Length == 0 ? $"{prefix}_{oldTable}" : $"{prefix}_{oldTable}_{oldWhat}";
        if (!name.StartsWith(head, StringComparison.Ordinal))
            return name;

        var renamed = newWhat.Length == 0 ? $"{prefix}_{newTable}" : $"{prefix}_{newTable}_{newWhat}";
        return renamed + name.Substring(head.Length);
    }
}
