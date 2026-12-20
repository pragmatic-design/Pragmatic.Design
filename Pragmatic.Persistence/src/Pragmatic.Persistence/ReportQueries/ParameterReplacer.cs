using System.Linq.Expressions;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     Puts an expression where a lambda reads its parameter: how a member's read becomes part of a composed query. Rebinding, not
///     <c>Expression.Invoke</c>, because EF Core translates the first and refuses the second.
/// </summary>
internal sealed class ParameterReplacer(ParameterExpression parameter, Expression replacement) : ExpressionVisitor
{
    /// <summary>The body of <paramref name="lambda" /> with <paramref name="replacement" /> for its single parameter.</summary>
    public static Expression Inline(LambdaExpression lambda, Expression replacement)
        => new ParameterReplacer(lambda.Parameters[0], replacement).Visit(lambda.Body);

    protected override Expression VisitParameter(ParameterExpression node) => node == parameter ? replacement : base.VisitParameter(node);
}
