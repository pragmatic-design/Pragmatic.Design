using System.Linq.Expressions;
using Pragmatic.Persistence.Sql.Planning;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     A join on the runtime path, rendered as the generator renders it: <c>Join</c>, <c>LeftJoin</c> and <c>RightJoin</c> with another chain, and
///     <c>SelectMany</c> over a collection navigation (LEFT with <c>DefaultIfEmpty()</c>). The other row sits under <c>j1</c>; the other chain's
///     filters and its entity's rules go in the ON clause (a filter on the optional side belongs to the join), except for a RIGHT join, whose
///     own filters and rules move there while the other chain's stay in the WHERE. The result selector is the row from here on: its columns and
///     reader are the ones the generator registered for that lambda (<see cref="SqlProjectionMap.Seen{TSelector}" />), and a later Where or OrderBy
///     reads its members through it, each member replaced by the expression that produced it.
/// </summary>
internal static partial class DynamicPlanner
{
    private const string JoinedAlias = "j1";

    /// <summary>The joined row: the two rows the result selector reads, and the selector, through which a member of the result is read.</summary>
    private sealed class JoinedRow(SqlEntityMap outer, SqlEntityMap inner, LambdaExpression result, SqlProjectionMap seen)
    {
        public SqlProjectionMap Seen => seen;

        /// <summary>A lambda over the result as a predicate or a column on the two rows.</summary>
        public string Translate(LambdaExpression lambda, bool predicate, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, List<string> joins, SqlCapture capture, HashSet<string>? innerAliases)
        {
            var body = new ResultMembers(lambda.Parameters[0], result).Visit(lambda.Body);
            var outerRow = new ExpressionTranslator(outer, result.Parameters[0], dialect, values, kinds, joins, capture, innerAliases);
            var innerRow = new ExpressionTranslator(inner, result.Parameters[1], dialect, values, kinds, joins, capture, innerAliases, JoinedAlias).ReadingAlso(outerRow);
            return predicate ? innerRow.Predicate(body) : innerRow.Column(body);
        }
    }

    /// <summary>Replaces each member of the result read in a lambda (<c>x.Name</c>) with the expression the result selector gave it (<c>c.Name</c>).</summary>
    private sealed class ResultMembers(ParameterExpression row, LambdaExpression result) : ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Expression != row)
                return base.VisitMember(node);
            switch (result.Body)
            {
                case NewExpression { Members: { } members } created:
                    for (var i = 0; i < members.Count; i++)
                    {
                        if (members[i].Name == node.Member.Name)
                            return created.Arguments[i];
                    }

                    break;
                case MemberInitExpression initialized:
                    foreach (var binding in initialized.Bindings)
                    {
                        if (binding is MemberAssignment assignment && assignment.Member.Name == node.Member.Name)
                            return assignment.Expression;
                    }

                    break;
            }

            throw new NotSupportedException($"'{node}' is not a member the join's result selector sets: read the members it projects.");
        }

        protected override Expression VisitParameter(ParameterExpression node)
            => node == row ? throw new NotSupportedException("After a join a lambda reads the members of the result (x => x.Name), not the row as a whole.") : node;
    }

    /// <summary>
    ///     Adds the join of <paramref name="step" /> to <paramref name="joins" /> and returns the joined row. For a RIGHT join, <paramref name="predicates" />
    ///     holds this chain's filters and rules, which move into the ON clause; the other chain's filters take their place.
    /// </summary>
    private static JoinedRow Join(MethodCallExpression step, SqlEntityMap map, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, List<string> joins, List<string> predicates, SqlCapture capture)
    {
        var name = step.Method.Name;
        var selectMany = name == "SelectMany";
        if (step.Arguments.Count != (selectMany ? 3 : 5))
            throw new NotSupportedException(selectMany
                ? "SelectMany on the runtime path takes the collection navigation and a result selector over both rows ((c, o) => new { c.Name, o.Number })."
                : $"{name} takes the other chain, the two key selectors and a result selector over both rows ((o, c) => new {{ o.Number, c.Name }}).");
        var result = Lambda(step.Arguments[^1]);
        if (SqlProjectionMap.For(result) is not { } seen || seen.Source != map.Type)
            throw new NotSupportedException($"The result selector of a {name} on the runtime path is read by the generator where it is written: write it in place, as a lambda that reads the columns of the two rows (not a navigation of either).");

        SqlEntityMap inner;
        string join;
        var innerFilters = new List<string>();
        if (selectMany)
            (inner, join) = CollectionJoin(Lambda(step.Arguments[1]), map, dialect, values, kinds, joins, capture);
        else
        {
            var (innerMap, innerSteps) = Chain(step.Arguments[1]);
            inner = innerMap;
            foreach (var innerStep in innerSteps)
            {
                switch (innerStep.Method.Name)
                {
                    case "Where":
                    {
                        var lambda = Lambda(innerStep.Arguments[1]);
                        innerFilters.Add(Translator(inner, lambda, dialect, values, kinds, joins, capture).Predicate(lambda.Body));
                        break;
                    }

                    case "AsNoTracking":
                        break;
                    default:
                        throw new NotSupportedException($"The other chain of a join filters its rows (Where) and nothing else ('{innerStep.Method.Name}' found): project, order and page the joined result.");
                }
            }

            foreach (var rule in inner.Rules)
            {
                var lambda = rule();
                innerFilters.Add(Translator(inner, lambda, dialect, values, kinds, joins, capture).Predicate(lambda.Body));
            }

            if (inner.RowPredicate is { } rowPredicate)
                innerFilters.Add(rowPredicate.Replace("t.\"", JoinedAlias + ".\""));
            var keys = Keys(Lambda(step.Arguments[2]), Lambda(step.Arguments[3]), map, inner, dialect, values, kinds, joins, capture);
            var filters = innerFilters.Select(f => $"({f})").ToList();
            if (name == "RightJoin")
            {
                // This chain's rows may be missing: its filters and rules pick the rows that may match, in the ON clause; the other chain's filter the result.
                var on = keys.Concat(predicates.Select(p => $"({p})")).ToList();
                predicates.Clear();
                predicates.AddRange(innerFilters);
                join = $"RIGHT JOIN \"{inner.Table}\" {JoinedAlias} ON {string.Join(" AND ", on)}";
            }
            else
                join = $"{(name == "LeftJoin" ? "LEFT" : "INNER")} JOIN \"{inner.Table}\" {JoinedAlias} ON {string.Join(" AND ", keys.Concat(filters))}";
        }

        joins.Add(join);
        if (result.Parameters.Count != 2 || result.Parameters[1].Type != inner.Type)
            throw new NotSupportedException($"The result selector of a {name} reads the two rows ({map.Type.Name} and {inner.Type.Name}).");
        return new JoinedRow(map, inner, result, seen);
    }

    /// <summary>The join of a collection navigation (<c>c =&gt; c.Orders</c>, LEFT with <c>.DefaultIfEmpty()</c>) on the child's foreign key, its fixed predicate and rules in the ON clause.</summary>
    private static (SqlEntityMap Child, string Join) CollectionJoin(LambdaExpression lambda, SqlEntityMap map, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, List<string> joins, SqlCapture capture)
    {
        var body = lambda.Body;
        var left = false;
        if (body is MethodCallExpression { Method.Name: "DefaultIfEmpty", Arguments.Count: 1 } defaulted && defaulted.Method.DeclaringType == typeof(Enumerable))
        {
            left = true;
            body = defaulted.Arguments[0];
        }

        if (body is not MemberExpression member || member.Expression != lambda.Parameters[0] || map.Collection(member.Member.Name) is not { IsLink: false } collection)
            throw new NotSupportedException($"SelectMany on the runtime path flattens a collection navigation of the row (c => c.Orders, or c => c.Orders.DefaultIfEmpty()): '{lambda}' is none.");
        var child = SqlEntityMap.For(collection.Child) ?? throw new InvalidOperationException($"No map is registered for {collection.Child.Name}.");
        if (collection.ForeignKeyColumns.Length != map.KeyColumns.Length)
            throw new NotSupportedException($"The collection '{collection.Property}' holds one foreign key column per key column of {map.Type.Name}.");
        var on = string.Join(" AND ", collection.ForeignKeyColumns.Select((c, i) => $"{JoinedAlias}.\"{c}\" = t.\"{map.KeyColumns[i]}\""));
        if (child.RowPredicate is { } rowPredicate)
            on += " AND " + rowPredicate.Replace("t.\"", JoinedAlias + ".\"");
        foreach (var rule in child.Rules)
        {
            var ruleLambda = rule();
            on += $" AND ({Translator(child, ruleLambda, dialect, values, kinds, joins, capture).Predicate(ruleLambda.Body)})";
        }

        return (child, $"{(left ? "LEFT" : "INNER")} JOIN \"{child.Table}\" {JoinedAlias} ON {on}");
    }

    /// <summary>The ON clause's key equalities, <c>j1.key = t.key</c>, one per member of a composite key (an anonymous object on each side).</summary>
    private static List<string> Keys(LambdaExpression outerKey, LambdaExpression innerKey, SqlEntityMap map, SqlEntityMap inner, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, List<string> joins, SqlCapture capture)
    {
        static IReadOnlyList<Expression> Parts(Expression body) => body is NewExpression created ? created.Arguments : [body];
        var outerParts = Parts(outerKey.Body);
        var innerParts = Parts(innerKey.Body);
        if (outerParts.Count != innerParts.Count)
            throw new NotSupportedException("The two keys of a join have the same members, in the same order.");
        var outerTranslator = new ExpressionTranslator(map, outerKey.Parameters[0], dialect, values, kinds, joins, capture);
        var innerJoins = new List<string>();
        var innerTranslator = new ExpressionTranslator(inner, innerKey.Parameters[0], dialect, values, kinds, innerJoins, capture, alias: JoinedAlias);
        var keys = new List<string>(outerParts.Count);
        for (var i = 0; i < outerParts.Count; i++)
            keys.Add($"{innerTranslator.Column(innerParts[i])} = {outerTranslator.Column(outerParts[i])}");
        if (innerJoins.Count > 0)
            throw new NotSupportedException("The inner key of a join is a column of the inner row itself: a navigation's column would join a table the ON clause comes before.");
        return keys;
    }

    private static ExpressionTranslator Translator(SqlEntityMap inner, LambdaExpression lambda, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, List<string> joins, SqlCapture capture)
        => new(inner, lambda.Parameters[0], dialect, values, kinds, joins, capture, alias: JoinedAlias);
}
