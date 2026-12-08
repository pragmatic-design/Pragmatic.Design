using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

/// <summary>
///     <c>Sum</c>, <c>Min</c>, <c>Max</c> and <c>Average</c> with a selector over a collection of the row (<c>o.Lines.Sum(l => l.Quantity * l.UnitPrice)</c>),
///     in any lambda: a correlated subquery over the child's table, the selector translated under the child's alias. A Sum of no rows is zero, as
///     in .NET; a Min, Max or Average of no rows is NULL, so the call must yield a nullable (<c>l => (int?)l.Quantity</c>).
/// </summary>
internal sealed partial class LambdaTranslator
{
    private static bool IsCollectionAggregate(IMethodSymbol method)
        => method.Name is "Sum" or "Min" or "Max" or "Average" && method.ContainingType.ToDisplayString() == "System.Linq.Enumerable";

    private string? CollectionAggregate(InvocationExpressionSyntax invocation, IMethodSymbol method, string path)
    {
        var reduced = method.ReducedFrom is not null;
        var receiver = reduced ? ((MemberAccessExpressionSyntax)invocation.Expression).Expression : invocation.ArgumentList.Arguments[0].Expression;
        var argumentIndex = reduced ? 0 : 1;
        if (invocation.ArgumentList.Arguments.Count != argumentIndex + 1 || invocation.ArgumentList.Arguments[argumentIndex].Expression is not LambdaExpressionSyntax selector)
            return Fail(invocation, $"{method.Name} over a collection takes a selector written here (o.Lines.{method.Name}(l => l.Quantity))");
        if (method.Name != "Sum" && !EntityModel.IsNullable(method.ReturnType))
            return Fail(invocation, $"{method.Name} of no rows is NULL: select a nullable (o.Lines.{method.Name}(l => (int?)l.Quantity))");

        var located = CollectionOf(receiver);
        if (located is null)
            return Fail(invocation, $"'{receiver}' is not a collection of the row ({method.Name} works on a collection navigation: o.Lines.{method.Name}(l => …))");
        var (owner, ownerAlias, collection) = located.Value;
        var alias = "c" + (_depth + 1);
        var correlation = Correlation(owner, ownerAlias, collection, alias, out var child, out var linkJoin, invocation);
        if (correlation is null || child is null)
            return null;
        if (!SqlInterceptorGenerator.TryParameter(_model, selector, out var parameter))
            return Fail(selector, "the selector takes one parameter, the child row");

        var nested = new LambdaTranslator(this, child, parameter, alias) { _outer = this };
        var body = SqlInterceptorGenerator.Body(selector);
        var value = nested.Translate(body, $"Captured.Lambda(Captured.Argument({path}, {argumentIndex}))", asPredicate: false);
        if (value is null)
            return Fail(selector, nested.Error ?? "the selector is outside the translated subset");

        var aggregate = method.Name switch
        {
            "Sum" => $"COALESCE(SUM({value}), 0)",
            "Average" => $"AVG({value}{AverageFactor(body, method.ReturnType)})",
            _ => $"{method.Name.ToUpperInvariant()}({value})",
        };
        LastColumn = null;
        var joins = string.Concat(nested._joins.Select(j => " " + j));
        return $"(SELECT {aggregate} FROM \"{child.Table}\" {alias}{(linkJoin is null ? "" : " " + linkJoin)}{joins} WHERE {correlation})";
    }

    /// <summary>
    ///     An integer's mean is an integer on SQL Server: a double's mean of one times 1E0, a decimal's times 1.0, as the declared aggregate
    ///     renders it; nothing for a value that is not an integer.
    /// </summary>
    private string AverageFactor(ExpressionSyntax body, ITypeSymbol result)
    {
        var averaged = _model.GetTypeInfo(Strip(body)).Type;
        if (averaged is null || !IsIntegerType(EntityModel.Unwrap(averaged).SpecialType))
            return "";
        return EntityModel.Unwrap(result).SpecialType == SpecialType.System_Decimal ? " * 1.0" : " * 1E0";
    }

    private static bool IsIntegerType(SpecialType type) => type is SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_Int32 or SpecialType.System_Int64;
}
