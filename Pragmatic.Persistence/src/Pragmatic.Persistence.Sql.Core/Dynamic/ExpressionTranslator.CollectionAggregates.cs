using System.Linq.Expressions;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     <c>Sum</c>, <c>Min</c>, <c>Max</c> and <c>Average</c> with a selector over a collection of the row, as the generator renders them: a correlated
///     aggregate over the child's table, zero for a Sum of no rows, NULL for the others, which must yield a nullable.
/// </summary>
internal sealed partial class ExpressionTranslator
{
    private static bool IsCollectionAggregate(MethodCallExpression call)
        => call.Method.DeclaringType == typeof(Enumerable) && call.Method.Name is "Sum" or "Min" or "Max" or "Average" && call.Arguments.Count == 2;

    private string CollectionAggregate(MethodCallExpression call)
    {
        var name = call.Method.Name;
        if (name != "Sum" && call.Method.ReturnType.IsValueType && Nullable.GetUnderlyingType(call.Method.ReturnType) is null)
            throw Unsupported(call, $"{name} of no rows is NULL: select a nullable (o.Lines.{name}(l => (int?)l.Quantity))");
        var receiver = call.Arguments[0];
        var (owner, ownerAlias, collection) = CollectionOf(receiver) ?? throw Unsupported(call, $"'{receiver}' is not a collection of the row ({name} works on a collection navigation)");
        var child = SqlEntityMap.For(collection.Child) ?? throw Unsupported(call, $"no map is registered for {collection.Child.Name}");
        var alias = "c" + (_depth + 1);
        var correlation = Correlation(owner, ownerAlias, collection, child, alias, call, out var linkJoin);
        var selector = Strip(call.Arguments[1]) as LambdaExpression ?? throw Unsupported(call, "the selector must be a lambda");
        var nested = new ExpressionTranslator(this, child, selector.Parameters[0], alias);
        var value = nested.Translate(selector.Body, asPredicate: false);
        var aggregate = name switch
        {
            "Sum" => $"COALESCE(SUM({value}), 0)",
            "Average" => $"AVG({value}{AverageFactor(selector.Body, call.Method.ReturnType)})",
            _ => $"{name.ToUpperInvariant()}({value})",
        };
        LastColumn = null;
        var joins = string.Concat(nested._joins.Select(j => " " + j));
        return $"(SELECT {aggregate} FROM \"{child.Table}\" {alias}{(linkJoin is null ? "" : " " + linkJoin)}{joins} WHERE {correlation})";
    }

    /// <summary>An integer's mean is an integer on SQL Server: a double's mean of one times 1E0, a decimal's times 1.0, as the generator renders it.</summary>
    private static string AverageFactor(Expression body, Type result)
    {
        var averaged = Strip(body).Type;
        averaged = Nullable.GetUnderlyingType(averaged) ?? averaged;
        if (averaged != typeof(int) && averaged != typeof(long) && averaged != typeof(short) && averaged != typeof(byte))
            return "";
        return (Nullable.GetUnderlyingType(result) ?? result) == typeof(decimal) ? " * 1.0" : " * 1E0";
    }
}
