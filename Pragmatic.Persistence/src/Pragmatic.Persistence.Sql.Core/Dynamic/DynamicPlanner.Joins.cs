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

    /// <summary>
    ///     The joined row: the two rows (each the parameter that stands for it), and the result selector's body over them, through which a member of
    ///     the result is read.
    /// </summary>
    private sealed class JoinedRow(SqlEntityMap outer, SqlEntityMap inner, ParameterExpression outerRow, ParameterExpression innerRow, Expression result, SqlProjectionMap seen)
    {
        public SqlProjectionMap Seen => seen;

        /// <summary>A lambda over the result as a predicate or a column on the two rows.</summary>
        public string Translate(LambdaExpression lambda, bool predicate, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, List<string> joins, SqlCapture capture, HashSet<string>? innerAliases)
        {
            var body = new ResultMembers(lambda.Parameters[0], result).Visit(lambda.Body);
            var outerTranslator = new ExpressionTranslator(outer, outerRow, dialect, values, kinds, joins, capture, innerAliases);
            var innerTranslator = new ExpressionTranslator(inner, innerRow, dialect, values, kinds, joins, capture, innerAliases, JoinedAlias).ReadingAlso(outerTranslator);
            return predicate ? innerTranslator.Predicate(body) : innerTranslator.Column(body);
        }
    }

    /// <summary>
    ///     Replaces each member of the result read in a lambda (<c>x.Name</c>) with the expression the result selector gave it (<c>c.Name</c>). A
    ///     <paramref name="forbidden" /> parameter (a GroupJoin's group) may not be reached that way.
    /// </summary>
    private sealed class ResultMembers(ParameterExpression row, Expression result, ParameterExpression? forbidden = null) : ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Expression != row)
                return base.VisitMember(node);
            var replaced = Member(node);
            return forbidden is not null && replaced == forbidden
                ? throw new NotSupportedException($"'{node}' is the GroupJoin's group: read it with the SelectMany that flattens it (x => x.Group.DefaultIfEmpty()).")
                : replaced;
        }

        private Expression Member(MemberExpression node)
        {
            switch (result)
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
        if (selectMany && Strip(step.Arguments[0]) is MethodCallExpression { Method.Name: "GroupJoin" } groupJoin && groupJoin.Method.DeclaringType == typeof(Queryable))
            return Flatten(groupJoin, step, map, dialect, values, kinds, joins, capture);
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
            (inner, innerFilters) = InnerChain(step.Arguments[1], dialect, values, kinds, joins, capture);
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
        return new JoinedRow(map, inner, result.Parameters[0], result.Parameters[1], result.Body, seen);
    }

    /// <summary>
    ///     A GroupJoin whose group a SelectMany flattens (<c>x =&gt; x.Group.DefaultIfEmpty()</c>: LEFT, or <c>x =&gt; x.Group</c>: INNER): the join of
    ///     the GroupJoin's chain and keys, the result read over the GroupJoin's outer row (its member in the GroupJoin's selector, <c>x.c</c>) and the
    ///     flattened row.
    /// </summary>
    private static JoinedRow Flatten(MethodCallExpression groupJoin, MethodCallExpression selectMany, SqlEntityMap map, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, List<string> joins, SqlCapture capture)
    {
        if (groupJoin.Arguments.Count != 5 || selectMany.Arguments.Count != 3)
            throw new NotSupportedException("A GroupJoin on the runtime path takes the other chain, the two keys and a selector keeping the row and the group ((c, g) => new { c, g }), then a SelectMany over the group with a result selector.");
        var grouped = Lambda(groupJoin.Arguments[4]);
        var collection = Lambda(selectMany.Arguments[1]);
        var result = Lambda(selectMany.Arguments[2]);
        if (SqlProjectionMap.For(result) is not { } seen || seen.Source != map.Type)
            throw new NotSupportedException("The result selector of the SelectMany after a GroupJoin is read by the generator where it is written: write both in place, the GroupJoin on an IQueryable of an entity.");
        var body = collection.Body;
        var left = false;
        if (body is MethodCallExpression { Method.Name: "DefaultIfEmpty", Arguments.Count: 1 } defaulted && defaulted.Method.DeclaringType == typeof(Enumerable))
        {
            left = true;
            body = defaulted.Arguments[0];
        }

        // The group, as the GroupJoin's selector names it: the collection must be that member, nothing else.
        if (body is not MemberExpression member || member.Expression != collection.Parameters[0] || new ResultMembers(collection.Parameters[0], grouped.Body).Visit(member) != grouped.Parameters[1])
            throw new NotSupportedException("The SelectMany after a GroupJoin flattens the group the GroupJoin's selector keeps (x => x.Group, or x => x.Group.DefaultIfEmpty()).");

        var (inner, innerFilters) = InnerChain(groupJoin.Arguments[1], dialect, values, kinds, joins, capture);
        var keys = Keys(Lambda(groupJoin.Arguments[2]), Lambda(groupJoin.Arguments[3]), map, inner, dialect, values, kinds, joins, capture);
        joins.Add($"{(left ? "LEFT" : "INNER")} JOIN \"{inner.Table}\" {JoinedAlias} ON {string.Join(" AND ", keys.Concat(innerFilters.Select(f => $"({f})")))}");
        // The result over the GroupJoin's outer row: x.c becomes c, the group may not be read there.
        var over = new ResultMembers(result.Parameters[0], grouped.Body, grouped.Parameters[1]).Visit(result.Body);
        return new JoinedRow(map, inner, grouped.Parameters[0], result.Parameters[1], over, seen);
    }

    /// <summary>The other chain of a join: its entity, and its filters and its entity's rules (under the joined alias) for the ON clause.</summary>
    private static (SqlEntityMap Inner, List<string> Filters) InnerChain(Expression other, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, List<string> joins, SqlCapture capture)
    {
        var (inner, steps) = Chain(other);
        var filters = new List<string>();
        foreach (var step in steps)
        {
            switch (step.Method.Name)
            {
                case "Where":
                {
                    var lambda = Lambda(step.Arguments[1]);
                    filters.Add(OnJoined(inner, lambda, dialect, values, kinds, capture));
                    break;
                }

                case "AsNoTracking":
                    break;
                default:
                    throw new NotSupportedException($"The other chain of a join filters its rows (Where) and nothing else ('{step.Method.Name}' found): project, order and page the joined result.");
            }
        }

        foreach (var rule in inner.Rules)
        {
            var lambda = rule();
            filters.Add(OnJoined(inner, lambda, dialect, values, kinds, capture));
        }

        if (inner.RowPredicate is { } rowPredicate)
            filters.Add(rowPredicate.Replace("t.\"", JoinedAlias + ".\""));
        return (inner, filters);
    }

    private static Expression Strip(Expression node) => node is UnaryExpression { NodeType: ExpressionType.Quote } quote ? quote.Operand : node;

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
            on += $" AND ({OnJoined(child, ruleLambda, dialect, values, kinds, capture)})";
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

    /// <summary>
    ///     A predicate on the joined row, for the ON clause: on that row's own columns, since a navigation's join would come after the ON clause
    ///     that reads it (the compiled chain makes such a chain a derived table).
    /// </summary>
    private static string OnJoined(SqlEntityMap inner, LambdaExpression lambda, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, SqlCapture capture)
    {
        var own = new List<string>();
        var text = new ExpressionTranslator(inner, lambda.Parameters[0], dialect, values, kinds, own, capture, alias: JoinedAlias).Predicate(lambda.Body);
        return own.Count == 0
            ? text
            : throw new NotSupportedException($"'{lambda}' filters the other row of a join through a navigation: on the runtime path the other chain's filters read its entity's own columns (the compiled chain, written on SqlQuery<T>, makes such a chain a derived table).");
    }
}
