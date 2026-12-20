using System.Data.Common;
using System.Globalization;
using System.Linq.Expressions;
using Pragmatic.Persistence.Sql.Planning;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     A GroupBy on the runtime path, rendered as the generator renders it: the key's columns (a column, or an anonymous object or a tuple of
///     them, through the row's navigations) in the GROUP BY, a Where on the groups in the HAVING, and a Select of <c>g.Key</c> and aggregates read
///     by the projection the generator registered for that lambda, with the key's columns in place of its tokens (<c>{key}</c>, <c>{key:N}</c>).
/// </summary>
internal static partial class DynamicPlanner
{
    /// <summary>The key's parts, in order: one unnamed for a scalar key, one per member of an anonymous object or a tuple (<c>ItemN</c>).</summary>
    private static List<(string Name, string Column)> GroupKeyOf(MethodCallExpression step, SqlEntityMap map, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, List<string> joins, SqlCapture capture, SqlCallerFamilies families)
    {
        if (step.Arguments.Count != 2)
            throw new NotSupportedException("GroupBy on the runtime path takes the key selector only: project the groups with a Select after it.");
        var lambda = Lambda(step.Arguments[1]);
        var translator = new ExpressionTranslator(map, lambda.Parameters[0], dialect, values, kinds, joins, capture, families: families);
        if (IsReportKey(lambda))
            return ReportKeyOf((MemberInitExpression)lambda.Body, translator, map);
        if (lambda.Body is not NewExpression created)
            return [("", translator.Column(lambda.Body))];
        var parts = new List<(string Name, string Column)>(created.Arguments.Count);
        for (var i = 0; i < created.Arguments.Count; i++)
            parts.Add((created.Members?[i].Name ?? "Item" + (i + 1).ToString(CultureInfo.InvariantCulture), translator.Column(created.Arguments[i])));
        return parts;
    }

    /// <summary>The Select on the groups: the registered projection's columns with the key's in place of its tokens, and its reader.</summary>
    private static (string Columns, Func<DbDataReader, SqlDialect, TResult> Read) Grouped<TResult>(
        SqlEntityMap map, LambdaExpression lambda, IReadOnlyList<(string Name, string Column)> key, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, List<string> joins, SqlCapture capture, SqlCallerFamilies families)
    {
        if (key is ReportKeyParts)
            return ReportRows<TResult>(map, lambda, key, dialect, values, kinds, joins, capture, families);
        if (SqlProjectionMap.For(lambda) is not { } seen || seen.Source != map.Type)
            throw new NotSupportedException("A Select on the groups of a runtime GroupBy is read by the generator where it is written: write it in place, as a lambda of g.Key and aggregates of the group.");
        var columns = seen.Columns.Select(c =>
        {
            if (c == "{key}")
                return key.Count == 1 && key[0].Name.Length == 0 ? key[0].Column : throw new NotSupportedException("The Select reads a scalar key and the GroupBy's is composite.");
            for (var i = 0; i < key.Count; i++)
                c = c.Replace("{key:" + i.ToString(CultureInfo.InvariantCulture) + "}", key[i].Column);
            return c.Contains("{key", StringComparison.Ordinal) ? throw new NotSupportedException("The Select reads a part of the key the GroupBy does not have.") : c;
        });
        return (string.Join(", ", columns), (r, d) => (TResult)seen.ReadBoxed(r, d)!);
    }
}
