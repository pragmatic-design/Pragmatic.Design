namespace Pragmatic.Persistence.DisplayNames;

/// <summary>
///     What the generator knows about a <c>[HasDisplayName]</c> entity at run time: the value of the pattern table's <c>EntityType</c> for it,
///     whether its rows belong to a tenant, and its statements in each SQL dialect (<see cref="DisplayNameRegistry" />).
/// </summary>
/// <param name="entityType">The pattern table's <c>EntityType</c> for this entity: the type's name.</param>
/// <param name="hasTenant">True when the entity's rows belong to a tenant: a recompute's first parameter is then the tenant.</param>
/// <param name="statements">The statements by dialect, keyed by the dialect's name (<c>PostgreSql</c>, <c>SqlServer</c>, <c>Sqlite</c>, <c>MySql</c>, <c>Oracle</c>).</param>
public sealed class DisplayNameEntity(string entityType, bool hasTenant, IReadOnlyDictionary<string, DisplayNameStatements> statements)
{
    /// <summary>The pattern table's <c>EntityType</c> for this entity.</summary>
    public string EntityType { get; } = Ensure.Ensure.ThrowIfNullOrEmpty(entityType);

    /// <summary>True when the entity's rows belong to a tenant.</summary>
    public bool HasTenant { get; } = hasTenant;

    /// <summary>The statements in <paramref name="dialect" />, with <paramref name="culture" /> as the default culture.</summary>
    /// <exception cref="NotSupportedException">The generator wrote none for the dialect.</exception>
    public DisplayNameStatements In(string dialect, string culture)
    {
        Ensure.Ensure.ThrowIfNull(dialect);
        Ensure.Ensure.ThrowIfNull(culture);
        return _inCulture.GetOrAdd((dialect, culture), key =>
        {
            if (!statements.TryGetValue(key.Dialect, out var written))
                throw new NotSupportedException($"{EntityType}'s display name has no statements for the {key.Dialect} dialect.");
            return written.In(key.Culture);
        });
    }

    // A handful of entries: the dialects a host speaks times the default languages its tenants configure.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string Dialect, string Culture), DisplayNameStatements> _inCulture = new();
}
