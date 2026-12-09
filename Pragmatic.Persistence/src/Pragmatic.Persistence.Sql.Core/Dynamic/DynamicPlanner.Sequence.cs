using System.Linq.Expressions;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>Which operators may follow a join, a GroupBy and a Select on the runtime path; the others are refused before anything is translated.</summary>
internal static partial class DynamicPlanner
{
    private static void RefuseOutOfSequence(List<MethodCallExpression> steps, MethodCallExpression step, bool joined, bool grouped, bool projected, bool reopened)
    {
        var name = step.Method.Name;
        if (joined && name is not ("Where" or "OrderBy" or "OrderByDescending" or "ThenBy" or "ThenByDescending" or "Skip" or "Take" or "Distinct" or "AsNoTracking"))
            throw new NotSupportedException($"'{name}' after a join is not translated on the runtime path: after it come Where, OrderBy/ThenBy, Skip, Take and Distinct over the result's members.");
        if (grouped && !projected && name is not ("Where" or "OrderBy" or "OrderByDescending" or "ThenBy" or "ThenByDescending" or "Select" or "AsNoTracking"))
            throw new NotSupportedException($"'{name}' after a GroupBy is not translated on the runtime path: after it come Where on the groups, OrderBy/ThenBy, then a Select of g.Key and aggregates.");
        if (projected && !joined && name is not ("Skip" or "Take" or "Distinct") && !(reopened && name is "Where" or "OrderBy" or "OrderByDescending" or "ThenBy" or "ThenByDescending"))
            throw new NotSupportedException($"'{name}' after a Select is not translated: put the filter and the ordering before the projection.");

        // A GroupBy over a projection would rebuild each aggregate's generic method over the entity's row: the generator translates it, this path does not.
        var following = steps.IndexOf(step) + 1;
        if (name == "Select" && !grouped && following < steps.Count && steps[following].Method.Name == "GroupBy")
            throw new NotSupportedException("A GroupBy after a Select is translated at compile time only (each aggregate would be rebuilt over the entity): write the chain on SqlQuery<T> (var), or group before the projection.");
    }
}
