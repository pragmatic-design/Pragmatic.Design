using System.Collections.Concurrent;

namespace Pragmatic.Persistence.Associations;

/// <summary>
///     The <see cref="AssociationRule" />s the generated module starts register: what every engine's save reads to judge a link, and to apply a
///     pair's policy when one of its records is deleted (<see cref="AssociationWriteJudge" />).
/// </summary>
/// <remarks>
///     Static, as the freeze and soft delete rules are: a rule is a fact about an entity type. Registering the same type again (a module loaded
///     twice) replaces it.
/// </remarks>
public static class AssociationRules
{
    private static readonly ConcurrentDictionary<Type, AssociationRule> s_rules = new();

    /// <summary>Registers an association entity; called by the generated module start.</summary>
    public static void Register(AssociationRule rule)
    {
        Ensure.Ensure.ThrowIfNull(rule);
        s_rules[rule.AssociationType] = rule;
    }

    /// <summary>The rule of <paramref name="type" />, or null when it is not an association entity.</summary>
    public static AssociationRule? For(Type type)
    {
        Ensure.Ensure.ThrowIfNull(type);
        return s_rules.TryGetValue(type, out var rule) ? rule : null;
    }

    /// <summary>Every pair that links a record of <paramref name="type" />, with its rule and the side the record is on.</summary>
    public static IEnumerable<(AssociationRule Rule, AssociationPair Pair, AssociationSide Side)> LinkingTo(Type type)
    {
        Ensure.Ensure.ThrowIfNull(type);
        foreach (var rule in s_rules.Values)
        {
            foreach (var pair in rule.Pairs)
            {
                if (pair.ParentType.IsAssignableFrom(type))
                    yield return (rule, pair, AssociationSide.Parent);
                if (pair.ChildType.IsAssignableFrom(type))
                    yield return (rule, pair, AssociationSide.Child);
            }
        }
    }

    /// <summary>Whether any rule is registered: a save with none skips the judgement entirely.</summary>
    public static bool Any => !s_rules.IsEmpty;
}
