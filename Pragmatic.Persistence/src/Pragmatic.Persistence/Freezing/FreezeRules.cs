using System.Collections.Concurrent;

namespace Pragmatic.Persistence.Freezing;

/// <summary>
///     The <see cref="FreezeRule" />s and <see cref="FrozenParentRule" />s the generated module starts register: what every engine's save reads
///     to refuse a write that reaches a frozen record.
/// </summary>
/// <remarks>
///     Static, as the soft delete rules are: a rule is a fact about an entity type, the same for every boundary and every unit of work.
///     Registering the same type again (a module loaded twice) replaces it.
/// </remarks>
public static class FreezeRules
{
    private static readonly ConcurrentDictionary<Type, FreezeRule> s_freezable = new();
    private static readonly ConcurrentDictionary<(Type Child, Type Parent), FrozenParentRule> s_parents = new();

    /// <summary>Registers a freezable entity; called by the generated module start.</summary>
    public static void Register(FreezeRule rule)
    {
        Ensure.Ensure.ThrowIfNull(rule);
        s_freezable[rule.EntityType] = rule;
    }

    /// <summary>Registers a child frozen with its parent; called by the generated module start.</summary>
    public static void Register(FrozenParentRule rule)
    {
        Ensure.Ensure.ThrowIfNull(rule);
        s_parents[(rule.ChildType, rule.ParentType)] = rule;
    }

    /// <summary>The rule of <paramref name="type" />, or of the type it derives from; null for an entity that cannot be frozen.</summary>
    public static FreezeRule? For(Type type)
    {
        Ensure.Ensure.ThrowIfNull(type);
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (s_freezable.TryGetValue(current, out var rule))
                return rule;
        }

        return null;
    }

    /// <summary>The freezable parents a row of <paramref name="child" /> is frozen with.</summary>
    public static IEnumerable<FrozenParentRule> ParentsOf(Type child)
    {
        Ensure.Ensure.ThrowIfNull(child);
        foreach (var rule in s_parents.Values)
        {
            if (rule.ChildType.IsAssignableFrom(child))
                yield return rule;
        }
    }

    /// <summary>Whether any child rule is registered: a save with none skips the parents' reads entirely.</summary>
    public static bool HasParentRules => !s_parents.IsEmpty;
}
