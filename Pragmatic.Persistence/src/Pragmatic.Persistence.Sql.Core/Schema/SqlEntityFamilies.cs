using Pragmatic.Persistence.Sql.Filters;

namespace Pragmatic.Persistence.Sql.Schema;

/// <summary>
///     A Pragmatic entity's filter families on the runtime path, as the generator compiled them from the predicates its plans carry: the slots
///     (<see cref="SqlFilterSlot" />, numbered as the text marks them, <c>{f:k}</c>…<c>{/f:k}</c>, the entity's own numbering that the planner
///     shifts after the slots of the entities a statement already reads); the marked predicates per dialect on the alias <c>t</c>, where the entity
///     is the statement's root (<see cref="Root" />) and where it is a to-one navigation's target (<see cref="Target" />: its live rows and its
///     tenancy, as a generated plan's join and EF Core's model filters keep), with the caller's values as tokens the planner numbers after the
///     statement's own (<c>{ft}</c> tenant, <c>{fu}</c> user, <c>{fs}</c> scopes, <c>{fn}</c> the instant); the slot of each of the entity's rules,
///     in <see cref="SqlEntityMap.Rules" />' order; the <c>[VisibleBy]</c> dimensions the text reads (<c>{fv:k}</c>). The statement is then a
///     filtered plan (<see cref="Planning.SqlPlanFilters" />): which predicates hold is decided per execution by the session's caller, as for a
///     generated chain.
/// </summary>
public sealed class SqlEntityFamilies(SqlFilterSlot[] slots, SqlDialectTexts root, SqlDialectTexts target, int[] ruleSlots, string[] dimensions)
{
    public SqlFilterSlot[] Slots { get; } = slots;

    /// <summary>The marked predicates where the entity is the root, before the identifiers' quoting; null in a dialect when it has no family.</summary>
    public SqlDialectTexts Root { get; } = root;

    /// <summary>The marked predicates where the entity is a to-one navigation's target, under <c>t</c>.</summary>
    public SqlDialectTexts Target { get; } = target;

    /// <summary>The slot of rule <c>i</c> of the map.</summary>
    public int[] RuleSlots { get; } = ruleSlots;

    /// <summary>The <c>[VisibleBy]</c> dimensions, by name: dimension <c>k</c> is marked <c>{fv:k}</c>.</summary>
    public string[] Dimensions { get; } = dimensions;
}
