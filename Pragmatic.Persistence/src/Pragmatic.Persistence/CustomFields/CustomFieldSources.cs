using System.Collections.Concurrent;
using Pragmatic.Identity;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     The source of each <see cref="HasCustomFieldsAttribute" /> entity type, registered by the module's generated start: what every engine's save
///     asks when it judges the custom field values it writes (<see cref="JudgeAsync" />).
/// </summary>
/// <remarks>
///     Static, as the freeze rules are: which source serves an entity is a fact about its type. The source itself is made per save, over the
///     caller's scope, so it reads with the caller's filters.
/// </remarks>
public static class CustomFieldSources
{
    private static readonly ConcurrentDictionary<Type, Func<IServiceProvider, ICustomFieldSource>> s_sources = new();

    /// <summary>Registers the source of an entity type; called by the generated module start.</summary>
    public static void Register(Type entityType, Func<IServiceProvider, ICustomFieldSource> source)
    {
        Ensure.Ensure.ThrowIfNull(entityType);
        Ensure.Ensure.ThrowIfNull(source);
        s_sources[entityType] = source;
    }

    /// <summary>
    ///     Sets on each of <paramref name="items" /> the part of its values <paramref name="caller" /> may read (<see cref="CustomFieldReads" />),
    ///     the definitions of <paramref name="entityType" /> read once. A type with no registered source has no definitions, and keeps no value.
    /// </summary>
    /// <remarks>
    ///     Called by the generated read of a query whose result carries the values: the result gets a new instance, so the one it was read with
    ///     — which a mapping in memory shares with the row — is left as it was.
    /// </remarks>
    public static async ValueTask KeepReadableAsync<T>(Type entityType, IEnumerable<T> items, Func<T, CustomFieldValues?> read,
        Action<T, CustomFieldValues> write, IServiceProvider services, ICurrentUser? caller, CancellationToken ct)
    {
        Ensure.Ensure.ThrowIfNull(entityType);
        Ensure.Ensure.ThrowIfNull(items);
        Ensure.Ensure.ThrowIfNull(read);
        Ensure.Ensure.ThrowIfNull(write);
        Ensure.Ensure.ThrowIfNull(services);

        IReadOnlyList<CustomFieldDefinition>? definitions = null;
        foreach (var item in items)
        {
            if (item is null || read(item) is not { Count: > 0 } values)
                continue;
            definitions ??= s_sources.TryGetValue(entityType, out var make)
                ? await make(services).DefinitionsAsync(entityType.Name, ct).ConfigureAwait(false)
                : [];
            write(item, values.ReadableBy(definitions, caller));
        }
    }

    /// <summary>
    ///     The custom fields of <paramref name="entityType" /> a grid may filter and sort on for <paramref name="caller" />: those it may read
    ///     (<see cref="CustomFieldReads.CanRead" />). A type with no registered source has none.
    /// </summary>
    public static async ValueTask<CustomFieldColumns> ColumnsAsync(Type entityType, IServiceProvider services, ICurrentUser? caller, CancellationToken ct)
    {
        Ensure.Ensure.ThrowIfNull(entityType);
        Ensure.Ensure.ThrowIfNull(services);
        if (!s_sources.TryGetValue(entityType, out var make))
            return CustomFieldColumns.None;
        var definitions = await make(services).DefinitionsAsync(entityType.Name, ct).ConfigureAwait(false);
        return new CustomFieldColumns(definitions.Where(d => d.CanRead(caller)));
    }

    /// <summary>
    ///     Judges the rows a save writes (<see cref="CustomFieldWriteJudge" />), each against its type's source over <paramref name="services" />,
    ///     and throws the first refusal. A type with no registered source has no definitions: any value it holds is refused as unknown.
    /// </summary>
    public static async ValueTask JudgeAsync(IReadOnlyList<CustomFieldWrite> writes, IServiceProvider services, ICurrentUser? currentUser, CancellationToken ct)
    {
        Ensure.Ensure.ThrowIfNull(writes);
        Ensure.Ensure.ThrowIfNull(services);
        if (writes.Count == 0)
            return;

        var made = new Dictionary<Type, ICustomFieldSource?>();
        var judge = new CustomFieldWriteJudge(currentUser,
            async (type, token) => SourceOf(type) is { } source
                ? await source.DefinitionsAsync(type.Name, token).ConfigureAwait(false)
                : [],
            async (type, set, key, token) => SourceOf(type) is { } source
                ? await source.OptionAsync(set, key, token).ConfigureAwait(false)
                : null);
        await judge.JudgeAsync(writes, ct).ConfigureAwait(false);

        ICustomFieldSource? SourceOf(Type type)
        {
            if (!made.TryGetValue(type, out var source))
                made[type] = source = s_sources.TryGetValue(type, out var make) ? make(services) : null;
            return source;
        }
    }
}
