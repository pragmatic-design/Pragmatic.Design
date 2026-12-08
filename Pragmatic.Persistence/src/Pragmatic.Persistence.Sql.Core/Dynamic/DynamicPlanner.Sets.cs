using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     A set operation on the runtime path (<c>Union</c>, <c>Concat</c>, <c>Except</c>, <c>Intersect</c>), rendered as the generator renders it: each
///     member a statement of the entity's rows with its columns as <c>cN</c>, the members joined by their operators; the ordering and the paging on the
///     compound itself, or on a wrapper (<c>SELECT t.c0… FROM (members) t</c>) for a Distinct, a count, a test, or a page SQL Server cannot order. The
///     other chain is read off the tree, as a join's or a subquery's source. A further operation nests what is there as one member, so the dialects'
///     precedences never apply. Translated every call: the other chain's steps are not in the shape the cache keys on.
/// </summary>
internal static partial class DynamicPlanner
{
    private static bool IsSetOperation(string name) => name is "Union" or "Concat" or "Except" or "Intersect";

    private static DynamicTranslation<TResult> Sets<TResult>(SqlSession session, SqlEntityMap map, List<MethodCallExpression> steps, string terminal, LambdaExpression? argument)
    {
        if (typeof(TResult) != map.Type)
            throw new NotSupportedException($"A set operation on the runtime path reads the entity's rows ({map.Type.Name}): project in the members' chains on the typed chain, or after the operation in a [Query].");
        if (argument is not null)
            throw new NotSupportedException($"{terminal}'s predicate after a set operation is not translated: filter the members' chains instead.");
        if (terminal is "SumAsync" or "MinAsync" or "MaxAsync" or "AverageAsync")
            throw new NotSupportedException("After a set operation the terminals read rows, count them or test them: the scalar aggregates work on one table.");

        var dialect = session.Dialect;
        var values = new List<object?>();
        var kinds = new List<SqlParamKind>();
        var first = steps.FindIndex(s => IsSetOperation(s.Method.Name));
        var level = new SetLevel(map.Columns.Length);
        level.Members.Add(("", Member(map, steps.GetRange(0, first), dialect, values, kinds)));
        var orderings = new List<string>();
        string? skip = null, take = null;
        var distinct = false;
        var wrapper = false; // past the first operation: the steps apply to the compound

        string Parameter(Expression captured)
        {
            var value = CaptureSource.Direct(captured, SqlCaptureKind.Value, "", "", null);
            values.Add(value);
            kinds.Add(SqlValue.KindOf(value));
            return "{" + (values.Count - 1).ToString(CultureInfo.InvariantCulture) + "}";
        }

        foreach (var step in steps.Skip(first))
        {
            var name = step.Method.Name;
            if (IsSetOperation(name))
            {
                if (wrapper && (orderings.Count > 0 || skip is not null || take is not null || distinct))
                    throw new NotSupportedException($"A further {name} after an ordering, a page or a Distinct is not translated: combine the members first, then order and page the result.");
                if (level.Members.Count > 1)
                    level = level.Nest(); // what is there becomes one member: the operators never rely on the dialect's precedence
                var (otherMap, otherSteps) = Chain(step.Arguments[1]);
                if (otherMap.Type != map.Type)
                    throw new NotSupportedException($"The members of a set operation read the same entity's rows ({map.Type.Name} and {otherMap.Type.Name}).");
                level.Members.Add((Operator(name), Member(otherMap, otherSteps, dialect, values, kinds)));
                wrapper = true;
                continue;
            }

            switch (name)
            {
                case "OrderBy" or "OrderByDescending" or "ThenBy" or "ThenByDescending":
                {
                    var lambda = Lambda(step.Arguments[1]);
                    var index = lambda.Body is MemberExpression member && member.Expression == lambda.Parameters[0] ? Array.FindIndex(map.Columns, c => c.Property == member.Member.Name) : -1;
                    if (index < 0)
                        throw new NotSupportedException($"After a set operation the ordering is on the entity's own columns (o => o.Column): '{lambda}' is none.");
                    if (!name.StartsWith("Then", StringComparison.Ordinal))
                        orderings.Clear();
                    orderings.Add("t.c" + index.ToString(CultureInfo.InvariantCulture) + (name.EndsWith("Descending", StringComparison.Ordinal) ? " DESC" : ""));
                    break;
                }

                case "Skip":
                    skip = Parameter(step.Arguments[1]);
                    break;
                case "Take":
                    take = Parameter(step.Arguments[1]);
                    break;
                case "Distinct":
                    distinct = true;
                    break;
                case "AsNoTracking":
                    break;
                default:
                    throw new NotSupportedException($"After a set operation only OrderBy/ThenBy, Skip, Take, Distinct and another operation apply; '{name}' goes in the members' chains.");
            }
        }

        var limit = terminal switch
        {
            "FirstOrDefaultAsync" or "FirstAsync" or "AnyAsync" => "1",
            "SingleAsync" or "SingleOrDefaultAsync" => "2",
            "CountAsync" => null,
            _ => take,
        };
        var scalar = terminal is "CountAsync" or "AnyAsync";
        var paged = skip is not null || limit is not null;
        var sql = new StringBuilder();
        if (!distinct && !scalar && !(dialect == SqlDialect.SqlServer && orderings.Count == 0 && paged))
        {
            // Flat: the compound itself, ordered on its result columns (cN) and paged.
            sql.Append(level.Compound());
            if (orderings.Count > 0)
                sql.Append(" ORDER BY ").Append(string.Join(", ", orderings.Select(o => o.Substring("t.".Length))));
            sql.Append(SqlDialects.Paging(dialect, skip, limit));
        }
        else
        {
            sql.Append("SELECT ");
            if (distinct)
                sql.Append("DISTINCT ");
            sql.Append(terminal switch
            {
                "CountAsync" => "COUNT(*)",
                "AnyAsync" => "1",
                _ => string.Join(", ", Enumerable.Range(0, map.Columns.Length).Select(i => "t.c" + i.ToString(CultureInfo.InvariantCulture))),
            });
            sql.Append(" FROM (").Append(level.Compound()).Append(") t");
            if (terminal != "CountAsync")
            {
                if (orderings.Count > 0 && !scalar)
                    sql.Append(" ORDER BY ").Append(string.Join(", ", orderings));
                else if (paged && dialect == SqlDialect.SqlServer)
                    sql.Append(" ORDER BY (SELECT NULL)");
                sql.Append(SqlDialects.Paging(dialect, skip, limit));
            }
        }

        var text = Finish(sql.ToString(), dialect, kinds);
        Func<System.Data.Common.DbDataReader, SqlDialect, TResult>? reader = scalar ? null : SqlEntityMap<TResult>.Current.Read;
        return new DynamicTranslation<TResult>(TextPlan(dialect, text, text, kinds, reader, null), values.ToArray());
    }

    private static string Operator(string name) => name switch
    {
        "Union" => "UNION",
        "Concat" => "UNION ALL",
        "Except" => "EXCEPT",
        _ => "INTERSECT",
    };

    /// <summary>
    ///     The other chain of a set operation or a join, read off the tree: the steps written on it from its root out, the root's map. A queryable held
    ///     in a variable is a constant of the tree: its own expression is read the same way.
    /// </summary>
    private static (SqlEntityMap Map, List<MethodCallExpression> Steps) Chain(Expression node)
    {
        var steps = new List<MethodCallExpression>();
        for (;;)
        {
            while (node is MethodCallExpression call && call.Arguments.Count > 0 && typeof(IQueryable).IsAssignableFrom(call.Arguments[0].Type))
            {
                steps.Add(call);
                node = call.Arguments[0];
            }

            if (node is ConstantExpression { Value: ISqlRoot } or not (ConstantExpression or MemberExpression))
                break;
            if (Captured.Evaluate(node) is not IQueryable queryable || queryable.Expression == node)
                break;
            node = queryable.Expression;
        }

        if (node is not ConstantExpression { Value: ISqlRoot root })
            throw new NotSupportedException("The other chain starts at session.Query<T>() of an [Entity], or at an IQueryable built on one: a queryable of another provider cannot be translated.");
        if (root.Raw is not null)
            throw new NotSupportedException("A hand-written statement (session.Sql<T>) is not the other chain of an operation on the runtime path: write the whole statement by hand.");
        var map = SqlEntityMap.For(root.EntityType) ?? throw new InvalidOperationException($"No map is registered for {root.EntityType.Name}.");
        steps.Reverse();
        return (map, steps);
    }

    /// <summary>A member of a set operation: the entity's rows its chain filters, the columns aliased <c>cN</c>, the rules and the fixed predicate as on any statement.</summary>
    private static string Member(SqlEntityMap map, List<MethodCallExpression> steps, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds)
    {
        var joins = new List<string>();
        var innerAliases = new HashSet<string>(StringComparer.Ordinal);
        var predicates = new List<string>();

        string Predicate(LambdaExpression lambda)
            => new ExpressionTranslator(map, lambda.Parameters[0], dialect, values, kinds, joins, null, innerAliases).Predicate(lambda.Body);

        foreach (var step in steps)
        {
            switch (step.Method.Name)
            {
                case "Where":
                    predicates.Add(Predicate(Lambda(step.Arguments[1])));
                    break;
                case "AsNoTracking":
                    break;
                default:
                    throw new NotSupportedException($"A member of a set operation filters its rows (Where) and nothing else ('{step.Method.Name}' found): order, page and project the result, after the operation.");
            }
        }

        foreach (var rule in map.Rules)
            predicates.Add(Predicate(rule()));
        if (map.RowPredicate is { } rowPredicate)
            predicates.Add(rowPredicate);

        var sql = new StringBuilder("SELECT ");
        sql.Append(string.Join(", ", map.Columns.Select((c, i) => $"{c.Select("t")} AS c{i.ToString(CultureInfo.InvariantCulture)}")));
        sql.Append(" FROM \"").Append(map.Table).Append("\" t");
        foreach (var join in joins)
            sql.Append(' ').Append(SqlNavigation.Inner(join, innerAliases));
        for (var i = 0; i < predicates.Count; i++)
            sql.Append(i == 0 ? " WHERE (" : " AND (").Append(predicates[i]).Append(')');
        return sql.ToString();
    }

    /// <summary>The members of one level of a set operation, with the operator before each; a nested level is one member, selected back as <c>cN</c>.</summary>
    private sealed class SetLevel(int columns)
    {
        public List<(string Operator, string Sql)> Members { get; } = [];

        public string Compound()
        {
            var sql = new StringBuilder();
            foreach (var (op, member) in Members)
            {
                if (op.Length > 0)
                    sql.Append(' ').Append(op).Append(' ');
                sql.Append(member);
            }

            return sql.ToString();
        }

        public SetLevel Nest()
        {
            var list = string.Join(", ", Enumerable.Range(0, columns).Select(i => $"t.c{i.ToString(CultureInfo.InvariantCulture)} AS c{i.ToString(CultureInfo.InvariantCulture)}"));
            var level = new SetLevel(columns);
            level.Members.Add(("", $"SELECT {list} FROM ({Compound()}) t"));
            return level;
        }
    }
}
