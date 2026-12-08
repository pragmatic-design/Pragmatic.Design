using System.Linq.Expressions;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     A chain over another root inside a lambda (<c>orders.Any(o =&gt; o.CustomerId == c.Id)</c>, <c>orders</c> an <c>IQueryable</c> of an entity, or
///     <c>session.Query&lt;Order&gt;()</c> written there), ending in <c>Any</c>, <c>All</c>, <c>Count</c>, <c>Min/Max/Sum/Average</c> or <c>Contains</c>:
///     a subquery of the statement under its own alias (<c>s1</c>, <c>s2</c>… by depth), as the generator renders it. The source is read off the
///     tree, its own steps (a filter another layer added) first, then the ones written here; its predicates read the enclosing rows (the correlation)
///     through the translators that own them. The target's fixed predicate (a derived type's rows, a [SoftDelete] entity's live ones) and its rules
///     apply, as on a join.
/// </summary>
internal sealed partial class ExpressionTranslator
{
    private ExpressionTranslator? _outer; // the enclosing statement's translator, inside a subquery: the rows a correlation reads

    /// <summary>This translator over a join's other row, reading the members of <paramref name="outer" />'s row through it (a predicate over both rows).</summary>
    public ExpressionTranslator ReadingAlso(ExpressionTranslator outer)
    {
        _outer = outer;
        return this;
    }

    /// <summary>The translator whose lambda declares <paramref name="parameter" />: this one, or one enclosing it.</summary>
    private ExpressionTranslator? OwnerOf(ParameterExpression parameter) => parameter == _parameter ? this : _outer?.OwnerOf(parameter);

    /// <summary>The parameter a member chain starts from, or null when it starts elsewhere (a captured value).</summary>
    private static ParameterExpression? RootParameter(MemberExpression member)
    {
        Expression? node = member;
        while (node is MemberExpression inner)
            node = inner.Expression is null ? null : Strip(inner.Expression);
        return node as ParameterExpression;
    }

    /// <summary>True for a terminal of System.Linq's Queryable over a chain that starts at a root of this session's kind: a subquery.</summary>
    private static bool IsRootSubquery(MethodCallExpression call)
        => call.Method.DeclaringType == typeof(Queryable) && call.Method.Name is "Any" or "All" or "Count" or "LongCount" or "Min" or "Max" or "Sum" or "Average" or "Contains";

    private string RootSubquery(MethodCallExpression call)
    {
        // The steps from the root out: those of the queryable's own tree (another layer's), then those written in this lambda.
        var written = new List<MethodCallExpression>();
        var node = call.Arguments[0];
        while (node is MethodCallExpression step && step.Method.DeclaringType == typeof(Queryable))
        {
            written.Add(step);
            node = step.Arguments[0];
        }

        if (OwnerOfAny(node))
            throw Unsupported(call, "a subquery's source is another root (session.Query<T>(), or an IQueryable of an entity), not a member of the row");
        var source = node is ConstantExpression { Value: ISqlRoot constantRoot } ? constantRoot : Captured.Evaluate(node);
        var steps = new List<MethodCallExpression>();
        var tree = source is IQueryable queryable ? queryable.Expression : node;
        while (tree is MethodCallExpression step)
        {
            steps.Add(step);
            tree = step.Arguments[0];
        }

        if (tree is not ConstantExpression { Value: ISqlRoot root })
            throw Unsupported(call, "a subquery starts at session.Query<T>() of an [Entity], or at an IQueryable built on one");
        if (root.Raw is not null)
            throw Unsupported(call, "a subquery over a hand-written statement (session.Sql<T>) is not translated");
        var target = SqlEntityMap.For(root.EntityType) ?? throw Unsupported(call, $"no map is registered for {root.EntityType.Name}");
        steps.Reverse();
        written.Reverse();
        steps.AddRange(written);

        var alias = "s" + (_depth + 1);
        var predicates = new List<string>();
        var joins = new List<string>();
        string? selected = null;
        foreach (var step in steps)
        {
            switch (step.Method.Name)
            {
                case "Where":
                {
                    var lambda = Lambda(step.Arguments[1], call);
                    var nested = Subquery(target, lambda, alias);
                    predicates.Add(nested.Predicate(lambda.Body));
                    Merge(joins, nested._joins);
                    break;
                }

                case "Select":
                {
                    var lambda = Lambda(step.Arguments[1], call);
                    var nested = Subquery(target, lambda, alias);
                    selected = nested.Column(lambda.Body);
                    Merge(joins, nested._joins);
                    break;
                }

                case "AsNoTracking":
                    break;
                default:
                    throw Unsupported(call, $"'{step.Method.Name}' is not translated inside a subquery (Where, Select for Contains)");
            }
        }

        if (target.RowPredicate is { } rowPredicate)
            predicates.Add(rowPredicate.Replace("t.\"", alias + ".\""));
        foreach (var rule in target.Rules)
        {
            var lambda = rule();
            var nested = Subquery(target, lambda, alias);
            predicates.Add(nested.Predicate(lambda.Body));
            Merge(joins, nested._joins);
        }

        // The terminal's own lambda: a predicate (Any, All, Count) or the value (Min, Max, Sum, Average).
        var name = call.Method.Name;
        string? inner = null;
        if (name != "Contains" && call.Arguments.Count > 1)
        {
            var lambda = Lambda(call.Arguments[1], call);
            var nested = Subquery(target, lambda, alias);
            inner = name is "Any" or "All" or "Count" or "LongCount" ? nested.Predicate(lambda.Body) : nested.Column(lambda.Body);
            Merge(joins, nested._joins);
        }

        if (selected is not null && name != "Contains")
            throw Unsupported(call, $"a Select inside a subquery names the column Contains looks in, not the rows {name} reads");
        LastColumn = null;
        var from = $"FROM \"{target.Table}\" {alias}{string.Concat(joins.Select(j => " " + j))}";
        string Where(string? extra)
        {
            var all = extra is null ? predicates : [.. predicates, extra];
            return all.Count == 0 ? "" : " WHERE " + string.Join(" AND ", all.Select(p => $"({p})"));
        }

        return name switch
        {
            "Any" => $"EXISTS (SELECT 1 {from}{Where(inner)})",
            "All" => inner is null ? throw Unsupported(call, "All takes a predicate") : $"NOT EXISTS (SELECT 1 {from}{Where($"NOT ({inner})")})",
            "Count" or "LongCount" => $"(SELECT COUNT(*) {from}{Where(inner)})",
            "Contains" => selected is null
                ? throw Unsupported(call, "Contains on a subquery follows a Select of one column: chain.Select(x => x.Key).Contains(value)")
                : $"{Translate(call.Arguments[1], false)} IN (SELECT {selected} {from}{Where(null)})",
            _ => inner is null
                ? throw Unsupported(call, $"{name} takes a lambda selecting the value")
                : $"(SELECT {(name == "Average" ? "AVG" : name.ToUpperInvariant())}({inner}) {from}{Where(null)})",
        };
    }

    /// <summary>A translator over the subquery's row, under its alias, reading the enclosing rows through this one.</summary>
    private ExpressionTranslator Subquery(SqlEntityMap target, LambdaExpression lambda, string alias)
        => new(this, target, lambda.Parameters[0], alias) { _outer = this };

    /// <summary>True when a lambda parameter of this translator or an enclosing one appears below.</summary>
    private bool OwnerOfAny(Expression node) => new ParameterFinder(this).Found(node);

    private static LambdaExpression Lambda(Expression argument, Expression call)
        => Strip(argument) as LambdaExpression ?? throw Unsupported(call, "a subquery's step takes a lambda written in place");

    private static void Merge(List<string> into, List<string> joins)
    {
        foreach (var join in joins)
        {
            if (!into.Contains(join))
                into.Add(join);
        }
    }
}
