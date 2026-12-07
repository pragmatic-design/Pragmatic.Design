using System.Linq.Expressions;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     A lambda invoked inside a tree (<c>Expression.Invoke(open, row)</c>, the way predicates are combined at runtime): its body with each parameter
///     replaced by the argument, as if written in place. Only the nodes above a parameter are rebuilt, so a captured value below is the same object
///     for the shape reader and the translator, and its leaf is found.
/// </summary>
internal sealed class InvokedLambda : ExpressionVisitor
{
    private readonly Dictionary<ParameterExpression, Expression> _arguments;

    private InvokedLambda(Dictionary<ParameterExpression, Expression> arguments) => _arguments = arguments;

    /// <summary>The body in place of the call; null when what is invoked is not a lambda written in the tree (a delegate value has no body to read).</summary>
    public static Expression? Inline(InvocationExpression invocation)
    {
        var target = invocation.Expression;
        while (target is UnaryExpression { NodeType: ExpressionType.Quote } quote)
            target = quote.Operand;
        if (target is not LambdaExpression lambda || lambda.Parameters.Count != invocation.Arguments.Count)
            return null;
        var arguments = new Dictionary<ParameterExpression, Expression>(lambda.Parameters.Count);
        for (var i = 0; i < lambda.Parameters.Count; i++)
            arguments[lambda.Parameters[i]] = invocation.Arguments[i];
        return new InvokedLambda(arguments).Visit(lambda.Body);
    }

    protected override Expression VisitParameter(ParameterExpression node) => _arguments.TryGetValue(node, out var argument) ? argument : node;
}
