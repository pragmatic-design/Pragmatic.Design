using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

/// <summary>
///     A collection of the row reduced to one column, in any projection (<c>o.Lines.Select(l => l.Sku).ToList()</c>): a correlated subquery that
///     returns the values as an array column does, so the member reads with the array column's reader. A native array on PostgreSQL
///     (<c>ARRAY(SELECT …)</c>), the JSON text of the array elsewhere, an empty array for a row without children. The elements come in no
///     particular order, as from a collection navigation. A list of objects is a declared DTO's collection, a companion statement.
/// </summary>
internal sealed partial class LambdaTranslator
{
    private static bool IsCollectionList(IMethodSymbol method)
        => method.Name is "ToList" or "ToArray" && method.ContainingType.ToDisplayString() == "System.Linq.Enumerable";

    private string? CollectionList(InvocationExpressionSyntax invocation, IMethodSymbol method, string path)
    {
        var source = method.ReducedFrom is not null ? ((MemberAccessExpressionSyntax)invocation.Expression).Expression : invocation.ArgumentList.Arguments.Count == 1 ? invocation.ArgumentList.Arguments[0].Expression : null;
        if (Strip(source!) is not InvocationExpressionSyntax select || _model.GetSymbolInfo(select).Symbol is not IMethodSymbol { Name: "Select" } selectMethod
            || selectMethod.ContainingType.ToDisplayString() != "System.Linq.Enumerable")
            return Fail(invocation, $"{method.Name} in a projection takes a collection of the row reduced to one column (o.Lines.Select(l => l.Sku).{method.Name}())");
        if (EntityModel.ArrayReader(method.ReturnType, out _) is null)
            return Fail(invocation, $"a nested collection in a projection is a list of one column (string, Guid, int or long): a list of objects is the collection of a [MapFrom] DTO, read by a companion statement");

        var reducedSelect = selectMethod.ReducedFrom is not null;
        var receiver = reducedSelect ? ((MemberAccessExpressionSyntax)select.Expression).Expression : select.ArgumentList.Arguments[0].Expression;
        var selectorIndex = reducedSelect ? 0 : 1;
        if (select.ArgumentList.Arguments.Count != selectorIndex + 1 || select.ArgumentList.Arguments[selectorIndex].Expression is not LambdaExpressionSyntax selector)
            return Fail(select, "the Select takes a selector written here (o.Lines.Select(l => l.Sku))");
        var located = CollectionOf(receiver);
        if (located is null)
            return Fail(invocation, $"'{receiver}' is not a collection of the row (a nested list reads a collection navigation: o.Lines.Select(l => l.Sku).{method.Name}())");
        var (owner, ownerAlias, collection) = located.Value;
        var alias = "c" + (_depth + 1);
        var correlation = Correlation(owner, ownerAlias, collection, alias, out var child, out var linkJoin, invocation);
        if (correlation is null || child is null)
            return null;
        if (!SqlInterceptorGenerator.TryParameter(_model, selector, out var parameter))
            return Fail(selector, "the selector takes one parameter, the child row");

        var nested = new LambdaTranslator(this, child, parameter, alias) { _outer = this };
        var value = nested.Translate(SqlInterceptorGenerator.Body(selector), $"Captured.Lambda(Captured.Argument(Captured.Argument({path}, 0), 1))", asPredicate: false);
        if (value is null)
            return Fail(selector, nested.Error ?? "the selector is outside the translated subset");

        var from = $"FROM \"{child.Table}\" {alias}{(linkJoin is null ? "" : " " + linkJoin)}{string.Concat(nested._joins.Select(j => " " + j))} WHERE {correlation}";
        var element = method.ReturnType is IArrayTypeSymbol array ? array.ElementType : ((INamedTypeSymbol)method.ReturnType).TypeArguments[0];
        var sqlServerElement = element.SpecialType == SpecialType.System_String
            ? $"NCHAR(34) + STRING_ESCAPE({value}, 'json') + NCHAR(34)"
            : element.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64 ? $"CONVERT(nvarchar(max), {value})" : $"NCHAR(34) + CONVERT(nvarchar(36), {value}) + NCHAR(34)";
        DialectPieces.Add(new DialectPiece(
            $"(SELECT json_group_array({value}) {from})",
            $"ARRAY(SELECT {value} {from})",
            $"(SELECT COALESCE('[' + STRING_AGG(CAST({sqlServerElement} AS nvarchar(max)), ',') + ']', '[]') {from})",
            $"(SELECT COALESCE(JSON_ARRAYAGG({value}), JSON_ARRAY()) {from})",
            $"(SELECT COALESCE(JSON_ARRAYAGG({value} RETURNING CLOB), TO_CLOB('[]')) {from})"));
        LastColumn = null;
        return "{d" + (DialectPieces.Count - 1) + "}";
    }
}
