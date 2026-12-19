using System.Data.Common;
using System.Globalization;
using System.Text;

namespace Pragmatic.Persistence.Sql.Planning;

/// <summary>
///     The caller's ids of each <c>[VisibleBy]</c> dimension a filtered plan reads (<see cref="SqlPlanFilters.Dimensions" />), where the statement
///     marks them (<c>{fv:k}</c>): on PostgreSQL one array parameter (<c>= ANY(@p)</c>), bound per call on the kept command; elsewhere one
///     parameter per id (<c>IN (@p_0, @p_1)</c>, <c>NULL</c> for none, which matches nothing), the command built per call as an IN list's is.
/// </summary>
public sealed partial class SqlPlan<T>
{
    private const string DimensionMark = "{fv:";

    private static string DimensionToken(int k) => DimensionMark + k.ToString(CultureInfo.InvariantCulture) + "}";

    /// <summary>The dimensions the variant's text marks, by their index in the plan.</summary>
    private int[] NamedDimensions(string sql)
    {
        if (_filters is not { Dimensions.Length: > 0 } filters || sql.IndexOf(DimensionMark, StringComparison.Ordinal) < 0)
            return [];
        var named = new List<int>(filters.Dimensions.Length);
        for (var k = 0; k < filters.Dimensions.Length; k++)
        {
            if (sql.Contains(DimensionToken(k), StringComparison.Ordinal))
                named.Add(k);
        }

        return [.. named];
    }

    /// <summary>On PostgreSQL each mark is its array parameter, the same text for every caller; elsewhere the marks stay, expanded per call.</summary>
    private string DimensionsAsArrays(string sql, int[] named, SqlDialect dialect)
    {
        if (dialect != SqlDialect.PostgreSql)
            return sql;
        foreach (var k in named)
            sql = sql.Replace(DimensionToken(k), "@p" + _filters!.DimensionParameter(k).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        return sql;
    }

    /// <summary>True when the variant's command is built per call: a dimension's ids are expanded into the text off PostgreSQL.</summary>
    private static bool ExpandsDimensions(Variant variant, SqlDialect dialect) => variant.Dimensions.Length > 0 && dialect != SqlDialect.PostgreSql;

    /// <summary>The caller's ids of the plan's dimension <paramref name="k" />; empty without filters.</summary>
    private Array IdsOf(SqlSession session, int k) => session.Filters?.DimensionIds(_filters!.Dimensions[k]) ?? Array.Empty<object>();

    /// <summary>Off PostgreSQL: each mark one parameter per id of the caller's, <c>NULL</c> for none; the items to bind after the others.</summary>
    private string ExpandDimensions(string sql, Variant variant, SqlSession session, out List<(string Name, object Value)> items)
    {
        items = [];
        if (!ExpandsDimensions(variant, session.Dialect))
            return sql;
        foreach (var k in variant.Dimensions)
        {
            var name = "@p" + _filters!.DimensionParameter(k).ToString(CultureInfo.InvariantCulture);
            var text = new StringBuilder();
            var n = 0;
            foreach (var id in IdsOf(session, k))
            {
                if (id is null)
                    continue;
                var item = name + "_" + n.ToString(CultureInfo.InvariantCulture);
                text.Append(n++ > 0 ? ", " : "").Append(item);
                items.Add((item, id));
            }

            sql = sql.Replace(DimensionToken(k), n == 0 ? "NULL" : text.ToString(), StringComparison.Ordinal);
        }

        return sql;
    }

    /// <summary>The expanded ids on the command, each typed by its value, after every other parameter.</summary>
    private static void AddDimensionItems(DbCommand command, List<(string Name, object Value)> items, SqlSession session)
    {
        if (items.Count == 0)
            return;
        foreach (var (name, value) in items)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            SqlValue.Configure(parameter, SqlValue.KindOf(value), session.Dialect);
            parameter.Value = SqlValue.ToDatabase(session.Dialect, value) ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }

        if (session.Dialect == SqlDialect.Oracle)
            SqlOracle.Adapt(command);
    }

    /// <summary>On PostgreSQL the arrays' parameters, after the predicates' values: untyped, the provider types each from its array.</summary>
    private void AddDimensionArrays(DbCommand command, Variant variant, SqlSession session)
    {
        if (session.Dialect != SqlDialect.PostgreSql)
            return;
        foreach (var k in variant.Dimensions)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@p" + _filters!.DimensionParameter(k).ToString(CultureInfo.InvariantCulture);
            SqlValue.Configure(parameter, SqlParamKind.Array, session.Dialect);
            command.Parameters.Add(parameter);
        }
    }

    /// <summary>On PostgreSQL the caller's ids on the arrays' parameters, from <paramref name="index" />; an empty set is NULL, which no row's value equals.</summary>
    private void BindDimensionArrays(DbCommand command, Variant variant, SqlSession session, int index)
    {
        if (session.Dialect != SqlDialect.PostgreSql)
            return;
        foreach (var k in variant.Dimensions)
        {
            var ids = IdsOf(session, k);
            command.Parameters[index++].Value = ids.Length == 0 ? DBNull.Value : ids;
        }
    }
}
