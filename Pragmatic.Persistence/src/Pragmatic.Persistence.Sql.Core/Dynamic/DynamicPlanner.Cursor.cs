using System.Globalization;
using System.Linq.Expressions;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>The cursor of a runtime chain (<c>After</c>, <c>Before</c>): the keyset predicate over the ordering's keys, one parameter per key.</summary>
internal static partial class DynamicPlanner
{
    /// <summary>
    ///     The cursor's items, one parameter per ordering key, through the key column's converter; the predicate goes after the rules. Before
    ///     compares the other way and flips the ORDER BY: the rows nearest before the cursor come first, the plan turns them back.
    /// </summary>
    private static string Cursor(MethodCallExpression step, List<string> orderings, List<(string Sql, bool Descending, SqlColumn? Column)> orderKeys, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, SqlCapture capture, out bool reversed)
    {
        var name = step.Method.Name;
        if (orderKeys.Count == 0)
            throw new NotSupportedException($"{name} continues an ordering: put OrderBy/ThenBy before it.");
        reversed = name == "Before";
        if (reversed)
        {
            for (var i = 0; i < orderings.Count; i++)
                orderings[i] = orderKeys[i].Sql + (orderKeys[i].Descending ? "" : " DESC");
        }

        var count = orderKeys.Count;
        var placeholders = new string[count];
        for (var i = 0; i < count; i++)
        {
            var index = i;
            var toStore = orderKeys[i].Column?.ToStore;
            var value = capture(step.Arguments[1], SqlCaptureKind.Value, "", "", cursor => toStore is null ? SqlKeyset.Item(cursor, index, count) : toStore(SqlKeyset.Item(cursor, index, count)));
            values.Add(value);
            kinds.Add(orderKeys[i].Column?.Kind ?? SqlValue.KindOf(value));
            placeholders[i] = "{" + (values.Count - 1).ToString(CultureInfo.InvariantCulture) + "}";
        }

        var flipped = reversed;
        return SqlKeyset.Predicate(dialect, orderKeys.Select(k => k.Sql).ToList(), orderKeys.Select(k => k.Descending != flipped).ToList(), placeholders);
    }
}
