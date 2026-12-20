namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     The filter families of a Pragmatic root on the runtime path (<see cref="SqlEntityFamilies" />): its marked predicates and its rules each in
///     their slot, gathered with those of the entities the statement joins (<see cref="SqlCallerFamilies" />), so the session's caller decides per
///     execution which predicates hold, as for a generated chain (<see cref="SqlPlanFilters" />).
/// </summary>
internal static partial class DynamicPlanner
{
    /// <summary>What every read of the root's rows carries: a Pragmatic entity's families, or the derived type's and live rows of any other.</summary>
    private static IEnumerable<string> RootPredicates(SqlEntityMap map, SqlCallerFamilies families)
    {
        if (!SqlCallerFamilies.Carries(map))
        {
            if (map.RowPredicate is { } rowPredicate) // a Pragmatic entity without its families compiled is refused here
                yield return rowPredicate;
            yield break;
        }

        if (map.FixedPredicate is { } fixedPredicate)
            yield return fixedPredicate; // a derived type's rows: not a family, never lifted
        if (families.Root(map) is { } text)
            yield return text;
    }

    /// <summary>A rule of a Pragmatic root in its slot (lifted by its name, as on EF Core); any other entity's as it is.</summary>
    private static string RulePredicate(SqlEntityMap map, int rule, string predicate, SqlCallerFamilies families)
        => SqlCallerFamilies.Carries(map) ? families.Rule(map, rule, predicate) : predicate;
}
