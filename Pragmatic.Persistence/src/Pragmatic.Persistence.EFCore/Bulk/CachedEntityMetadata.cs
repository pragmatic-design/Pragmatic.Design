using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Pragmatic.Persistence.EFCore.Bulk;

/// <summary>
///     Cached table and column metadata resolved from the EF Core model.
///     Immutable after construction; safe to share across threads.
/// </summary>
internal sealed class CachedEntityMetadata
{
    /// <summary>The database table name.</summary>
    public required string TableName { get; init; }

    /// <summary>The database schema (null for SQLite or default schema).</summary>
    public required string? Schema { get; init; }

    /// <summary>
    ///     Column mappings: PropertyName to (ColumnName, Role).
    ///     Preserves the order from the descriptor.
    /// </summary>
    public required (string PropertyName, string ColumnName, BulkColumnRole Role)[] Columns { get; init; }

    /// <summary>
    ///     The converter EF Core's model applies to a column, by the descriptor's property name: an enum's number, an option set's
    ///     key, a list's JSON. A column EF Core writes as the entity holds it has none.
    /// </summary>
    public IReadOnlyDictionary<string, ValueConverter> Converters { get; init; } = new Dictionary<string, ValueConverter>();

    /// <summary>
    ///     The store type a value is cast to in the statement, by the descriptor's property name: a PostgreSQL <c>jsonb</c> or <c>json</c>
    ///     column, which does not take the text parameter its converter produces without one.
    /// </summary>
    public IReadOnlyDictionary<string, string> StoreCasts { get; init; } = new Dictionary<string, string>();

    /// <summary>The detected database provider type.</summary>
    public required ProviderType Provider { get; init; }

    /// <summary>
    ///     The columns of the unique index that holds the logic key, in the index's order: the logic-key columns, and the tenant's when the
    ///     key is unique per tenant. Null when EF Core's model has no such index, and the upsert matches on the logic-key columns alone.
    /// </summary>
    /// <remarks>
    ///     An upsert by the logic key matches the rows that index tells apart. A per-tenant key's index is <c>(TenantId, key)</c>: matching on
    ///     the key alone names no index on PostgreSQL and SQLite, which refuse the statement, and on SQL Server it matches the row with the
    ///     same key in another tenant (#1169).
    /// </remarks>
    public (string PropertyName, string ColumnName, BulkColumnRole Role)[]? LogicKeyIndexColumns { get; init; }

    /// <summary>
    ///     The predicate of that index, as EF Core's model holds it (<c>HasFilter</c>, raw SQL of the provider); null when it is not partial.
    /// </summary>
    /// <remarks>
    ///     A soft-delete entity's logic-key index leaves the deleted rows out. The upsert matches the rows the index holds, so it carries
    ///     the same predicate: PostgreSQL and SQLite infer a partial index only from a conflict target that repeats it, and SQL Server's
    ///     MERGE would otherwise match a deleted row (#1169).
    /// </remarks>
    public string? LogicKeyIndexFilter { get; init; }
}
