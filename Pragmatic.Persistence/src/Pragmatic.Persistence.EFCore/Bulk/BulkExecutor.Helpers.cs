using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Pragmatic.Persistence.EFCore.Bulk;

public static partial class BulkExecutor
{
    /// <summary>
    ///     Builds entity metadata (table name, column mappings, provider) from the EF Core model.
    ///     Called once per entity/provider combination and cached.
    /// </summary>
    private static CachedEntityMetadata BuildMetadata<T>(
        DbContext db,
        BulkEntityDescriptor<T> descriptor) where T : class
    {
        var entityType = db.Model.FindEntityType(typeof(T))
                         ?? throw new InvalidOperationException(
                             $"Entity type '{typeof(T).FullName}' is not part of the EF Core model for DbContext '{db.GetType().FullName}'.");

        var tableName = entityType.GetTableName()
                        ?? throw new InvalidOperationException(
                            $"Entity type '{typeof(T).FullName}' does not have a table mapping.");

        var schema = entityType.GetSchema();
        var provider = DetectProvider(db);

        var storeObject = StoreObjectIdentifier.Table(tableName, schema);

        var columns = new (string PropertyName, string ColumnName, BulkColumnRole Role)[descriptor.Columns.Length];
        var converters = new Dictionary<string, ValueConverter>(StringComparer.Ordinal);
        var storeCasts = new Dictionary<string, string>(StringComparer.Ordinal);

        for (var i = 0; i < descriptor.Columns.Length; i++)
        {
            var (propertyName, role) = descriptor.Columns[i];
            var property = FindMappedProperty(entityType, propertyName)
                           ?? throw new InvalidOperationException(
                               $"The bulk descriptor of '{typeof(T).FullName}' names '{propertyName}', which EF Core's model does not map.");

            columns[i] = (propertyName, property.GetColumnName(storeObject) ?? property.GetColumnName(), role);

            if (property.GetTypeMapping().Converter is { } converter)
                converters[propertyName] = converter;

            // A JSON column on PostgreSQL refuses a text parameter ("column is of type jsonb but expression is of type text").
            if (provider == ProviderType.PostgreSql && property.GetColumnType(storeObject) is { } storeType and ("jsonb" or "json"))
                storeCasts[propertyName] = storeType;
        }

        RefuseUncoveredColumns(entityType, storeObject, columns);

        var logicKeyIndex = LogicKeyIndexOf(entityType, columns);
        return new CachedEntityMetadata
        {
            TableName = tableName,
            Schema = schema,
            Columns = columns,
            Converters = converters,
            StoreCasts = storeCasts,
            Provider = provider,
            LogicKeyIndexColumns = logicKeyIndex?.Columns,
            LogicKeyIndexFilter = logicKeyIndex?.Filter,
        };
    }

    /// <summary>
    ///     The unique index that holds the logic key: the smallest one whose properties include every logic-key column, the tenant's
    ///     beside them when the key is unique per tenant. Its columns come from <paramref name="columns" />; null when there is no logic key,
    ///     no such index, or one with a property the descriptor does not write.
    /// </summary>
    private static ((string PropertyName, string ColumnName, BulkColumnRole Role)[] Columns, string? Filter)? LogicKeyIndexOf(
        IEntityType entityType,
        (string PropertyName, string ColumnName, BulkColumnRole Role)[] columns)
    {
        var logicKey = columns.Where(c => c.Role == BulkColumnRole.LogicKey).Select(c => c.PropertyName).ToHashSet(StringComparer.Ordinal);
        if (logicKey.Count == 0)
            return null;

        var index = entityType.GetIndexes()
            .Where(i => i.IsUnique && logicKey.All(k => i.Properties.Any(p => p.Name == k)))
            .OrderBy(i => i.Properties.Count)
            .FirstOrDefault();
        if (index is null)
            return null;

        var indexColumns = new (string PropertyName, string ColumnName, BulkColumnRole Role)[index.Properties.Count];
        for (var i = 0; i < indexColumns.Length; i++)
        {
            var match = Array.FindIndex(columns, c => c.PropertyName == index.Properties[i].Name);
            if (match < 0)
                return null;
            indexColumns[i] = columns[match];
        }

        return (indexColumns, index.GetFilter());
    }

    /// <summary>
    ///     Detects the database provider from the DbContext, caching by DbContext type.
    /// </summary>
    private static ProviderType DetectProvider(DbContext db)
    {
        return ProviderCache.GetOrAdd((db.GetType(), db.Database.ProviderName), _ =>
        {
            var providerName = db.Database.ProviderName ?? string.Empty;

            if (providerName.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
                return ProviderType.SqlServer;
            if (providerName.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
                return ProviderType.PostgreSql;
            if (providerName.Contains("Sqlite", StringComparison.OrdinalIgnoreCase))
                return ProviderType.Sqlite;

            throw new InvalidOperationException(
                $"Unsupported database provider '{providerName}'. " +
                "BulkExecutor supports SQL Server, PostgreSQL, and SQLite.");
        });
    }

    /// <summary>
    ///     Quotes a database identifier according to the provider's convention.
    /// </summary>
    private static string QuoteIdentifier(string name, ProviderType provider)
    {
        // Double the delimiter so a name containing it stays well-formed. Names come from EF
        // metadata (compile-time), so this is latent robustness, not an injection fix — but it matches
        // HierarchyCteSql/TimelineCteSql and avoids broken SQL if a [Table]/[Column] ever contains one.
        return provider switch
        {
            ProviderType.SqlServer => $"[{name.Replace("]", "]]")}]",
            // PostgreSQL / SQLite: quote to handle reserved words and special characters.
            ProviderType.PostgreSql or ProviderType.Sqlite => $"\"{name.Replace("\"", "\"\"")}\"",
            _ => name
        };
    }

    /// <summary>
    ///     Formats the fully qualified table name including schema if present.
    /// </summary>
    private static string FormatTableName(CachedEntityMetadata metadata)
    {
        var quotedTable = QuoteIdentifier(metadata.TableName, metadata.Provider);

        if (metadata.Schema is not null && metadata.Provider != ProviderType.Sqlite)
        {
            var quotedSchema = QuoteIdentifier(metadata.Schema, metadata.Provider);
            return $"{quotedSchema}.{quotedTable}";
        }

        return quotedTable;
    }

    /// <summary>
    ///     Creates and adds a DbParameter to the command.
    /// </summary>
    private static void AddParameter(DbCommand cmd, string name, object? value)
    {
        var param = cmd.CreateParameter();
        param.ParameterName = name;
        param.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(param);
    }
}
