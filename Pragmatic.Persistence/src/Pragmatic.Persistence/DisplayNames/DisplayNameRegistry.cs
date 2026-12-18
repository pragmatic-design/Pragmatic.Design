using System.Collections.Concurrent;

namespace Pragmatic.Persistence.DisplayNames;

/// <summary>
///     The <see cref="DisplayNameEntity" /> of each <c>[HasDisplayName]</c> entity type, registered by the module's generated start: what every
///     engine's save asks to recompute the name of a row it wrote.
/// </summary>
/// <remarks>
///     Static, as <c>CustomFieldSources</c> is: which statements name an entity is a fact about its type. Keyed by the type, never by its name:
///     two boundaries may each have an entity of the same name. The recompute job and the trigger install are generated per boundary and name
///     their types.
/// </remarks>
public static class DisplayNameRegistry
{
    private static readonly ConcurrentDictionary<Type, DisplayNameEntity> s_byType = new();

    /// <summary>Registers the statements of an entity type; called by the generated module start.</summary>
    public static void Register(Type entityType, DisplayNameEntity entity)
    {
        Ensure.Ensure.ThrowIfNull(entityType);
        Ensure.Ensure.ThrowIfNull(entity);
        s_byType[entityType] = entity;
    }

    /// <summary>The statements of <paramref name="entityType" />; null when it has no <c>[HasDisplayName]</c> registered.</summary>
    public static DisplayNameEntity? Of(Type entityType)
    {
        Ensure.Ensure.ThrowIfNull(entityType);
        return s_byType.TryGetValue(entityType, out var entity) ? entity : null;
    }
}
