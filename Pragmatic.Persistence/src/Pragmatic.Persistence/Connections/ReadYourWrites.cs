using System.Collections.Concurrent;
using Pragmatic.Caching;

namespace Pragmatic.Persistence.Connections;

/// <summary>
///     Who wrote a moment ago, so their next reads go to the primary: a caller, in their tenant, is marked after each successful write and
///     reads from the primary until <see cref="ReadYourWritesOptions.Window" /> has passed. Registered by the host when a database declares a
///     read connection.
/// </summary>
/// <remarks>
///     <para>
///         The mark is kept in the application's <see cref="ICacheStack" /> when it has one, so it holds across instances when that cache is
///         distributed; without one it is kept in this process, which holds on a single instance only.
///     </para>
///     <para>
///         A caller with no id (anonymous, a job without a user) is not marked: the window is someone's, and nobody's write cannot name whose.
///     </para>
/// </remarks>
public sealed class ReadYourWrites(ReadYourWritesOptions options, ICacheStack? cache = null, TimeProvider? clock = null)
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _local = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>Marks <paramref name="user" /> in <paramref name="tenant" /> as having just written.</summary>
    public async ValueTask MarkWrittenAsync(string? tenant, string? user, CancellationToken ct = default)
    {
        if (options.Window <= TimeSpan.Zero || string.IsNullOrEmpty(user))
            return;

        var key = KeyOf(tenant, user);
        if (cache is not null)
        {
            await cache.SetAsync(key, true, CacheEntryOptions.WithDuration(options.Window), ct).ConfigureAwait(false);
            return;
        }

        _local[key] = _clock.GetUtcNow() + options.Window;
    }

    /// <summary>Whether <paramref name="user" /> in <paramref name="tenant" /> wrote within the window, and so reads from the primary.</summary>
    public async ValueTask<bool> WroteRecentlyAsync(string? tenant, string? user, CancellationToken ct = default)
    {
        if (options.Window <= TimeSpan.Zero || string.IsNullOrEmpty(user))
            return false;

        var key = KeyOf(tenant, user);
        if (cache is not null)
        {
            var (found, _) = await cache.TryGetAsync<bool>(key, ct).ConfigureAwait(false);
            return found;
        }

        if (!_local.TryGetValue(key, out var until))
            return false;
        if (until > _clock.GetUtcNow())
            return true;

        _local.TryRemove(new KeyValuePair<string, DateTimeOffset>(key, until));
        return false;
    }

    // The tenant and the user, each length-prefixed so no pair of ids can spell another pair's key.
    private static string KeyOf(string? tenant, string user)
        => $"pragmatic:read-your-writes:{tenant?.Length ?? -1}:{tenant}:{user}";
}
