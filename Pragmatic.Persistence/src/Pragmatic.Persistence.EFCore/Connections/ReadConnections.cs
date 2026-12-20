using System.Collections.Concurrent;
using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Configuration;

namespace Pragmatic.Persistence.EFCore.Connections;

/// <summary>
///     The read connection of each database that declares one, by the connection string of its primary: what
///     <see cref="ReadConnectionInterceptor" /> opens a read on. Built once, from the host's final configuration and the keys
///     <see cref="ReadConnectionKeys" /> recorded.
/// </summary>
/// <remarks>
///     <para>A database whose read key has no value, or the primary's own value, gets no entry: it reads its primary.</para>
///     <para>
///         ⚠️ A connection is matched to its primary by the keywords the configured string sets, not by the text. A provider rewrites the
///         string it is given: EF Core's SQL Server provider spells every keyword its own way (<c>Server</c> becomes <c>Data Source</c>) and
///         adds an <c>Application Name</c>, so the text a connection carries is never the text in the configuration. Each keyword is read
///         through the provider's own builder, which knows its synonyms, and a keyword the provider added is not compared.
///     </para>
/// </remarks>
public sealed class ReadConnections
{
    private readonly List<(string Primary, string Read)> _pairs = [];

    // The read string of each connection string a connection carried, once matched: the match parses, an open must not.
    private readonly ConcurrentDictionary<string, string?> _readByActual = new(StringComparer.Ordinal);

    // The connection string each connection was created with, seen before anything rewrote it: a connection reused across opens carries
    // the read string after a read, and the next open must still find its primary.
    private readonly ConditionalWeakTable<DbConnection, string> _primaries = new();

    /// <summary>Reads each declared pair of keys from <paramref name="configuration" />.</summary>
    public ReadConnections(IConfiguration configuration, ReadConnectionKeys keys)
    {
        Ensure.Ensure.ThrowIfNull(configuration);
        Ensure.Ensure.ThrowIfNull(keys);
        foreach (var (primaryKey, readKey) in keys.Pairs)
        {
            var primary = configuration[primaryKey];
            var read = configuration[readKey];
            if (!string.IsNullOrWhiteSpace(primary) && !string.IsNullOrWhiteSpace(read) && !string.Equals(primary, read, StringComparison.Ordinal))
                _pairs.Add((primary, read));
        }
    }

    /// <summary>The read connection string declared for the database <paramref name="connection" /> opens; null when it declares none.</summary>
    public string? ReadOf(DbConnection connection)
    {
        Ensure.Ensure.ThrowIfNull(connection);
        if (_pairs.Count == 0)
            return null;
        return _readByActual.GetOrAdd(PrimaryOf(connection), static (actual, state) => state.Self.Match(actual, state.Connection), (Self: this, Connection: connection));
    }

    internal string PrimaryOf(DbConnection connection) => _primaries.GetValue(connection, static c => c.ConnectionString);

    /// <summary>The read string of the pair whose primary sets every keyword as <paramref name="actual" /> does; the most specific one wins.</summary>
    private string? Match(string actual, DbConnection connection)
    {
        foreach (var (primary, read) in _pairs)
        {
            if (string.Equals(primary, actual, StringComparison.Ordinal))
                return read;
        }

        var factory = DbProviderFactories.GetFactory(connection);
        var carried = Builder(factory, actual);
        string? best = null;
        var bestKeywords = 0;
        foreach (var (primary, read) in _pairs)
        {
            var declared = new DbConnectionStringBuilder { ConnectionString = primary }; // the keywords as written, synonyms not resolved
            var typed = Builder(factory, primary);
            var keywords = 0;
            var all = true;
            foreach (string keyword in declared.Keys)
            {
                keywords++;
                if (!carried.TryGetValue(keyword, out var value) || !typed.TryGetValue(keyword, out var expected) || !Equals(value, expected))
                {
                    all = false;
                    break;
                }
            }

            if (all && keywords > bestKeywords)
                (best, bestKeywords) = (read, keywords);
        }

        return best;
    }

    private static DbConnectionStringBuilder Builder(DbProviderFactory? factory, string connectionString)
    {
        var builder = factory?.CreateConnectionStringBuilder() ?? new DbConnectionStringBuilder();
        builder.ConnectionString = connectionString;
        return builder;
    }
}
