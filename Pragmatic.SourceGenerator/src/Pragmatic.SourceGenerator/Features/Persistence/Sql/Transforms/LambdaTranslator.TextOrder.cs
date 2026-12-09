using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

/// <summary>
///     The way C# orders text: <c>string.Compare(a, b)</c> or <c>a.CompareTo(b)</c> compared with zero is the relational operator on the
///     two operands, by the column's collation. With a <c>StringComparison</c> (or the <c>ignoreCase</c> flag) the operands are compared as
///     LIKE compares them: ordinal as written, or LOWER on both sides; a culture's rules are refused.
/// </summary>
internal sealed partial class LambdaTranslator
{
    /// <summary>
    ///     True when <paramref name="binary" /> compares a text comparison with zero; <paramref name="sql" /> is then the translation, or null
    ///     with the error set.
    /// </summary>
    private bool TryTextOrder(BinaryExpressionSyntax binary, string op, string path, out string? sql)
    {
        sql = null;
        bool flipped;
        InvocationExpressionSyntax compare;
        string comparePath;
        if (IsZero(binary.Right) && Strip(binary.Left) is InvocationExpressionSyntax left && TextCompareOperands(left) is not null)
            (compare, flipped, comparePath) = (left, false, $"Captured.Left({path})");
        else if (IsZero(binary.Left) && Strip(binary.Right) is InvocationExpressionSyntax right && TextCompareOperands(right) is not null)
            (compare, flipped, comparePath) = (right, true, $"Captured.Right({path})");
        else
            return false;

        var operands = TextCompareOperands(compare)!.Value;
        var ignoreCase = false;
        if (operands.Comparison is { } comparison)
        {
            if (_model.GetTypeInfo(comparison).Type?.SpecialType == SpecialType.System_Boolean)
            {
                if (_model.GetConstantValue(comparison).Value is not bool flag)
                {
                    sql = Fail(comparison, "the ignoreCase flag must be a constant");
                    return true;
                }

                ignoreCase = flag;
            }
            else if (TextComparison.IgnoresCase(_model, comparison, out var refused) is { } ignores)
                ignoreCase = ignores;
            else
            {
                sql = Fail(comparison, refused);
                return true;
            }
        }

        // Zero on the left reads the comparison the other way round: 0 > Compare(a, b) is a < b.
        if (flipped)
            op = op switch { "<" => ">", ">" => "<", "<=" => ">=", ">=" => "<=", _ => op };

        _convertedColumn = ConvertedColumnOf(operands.A) ?? ConvertedColumnOf(operands.B);
        var a = Translate(operands.A, operands.APath(comparePath), asPredicate: false);
        var b = Translate(operands.B, operands.BPath(comparePath), asPredicate: false);
        _convertedColumn = null;
        sql = a is null || b is null ? null : ignoreCase ? $"LOWER({a}) {op} LOWER({b})" : $"{a} {op} {b}";
        return true;
    }

    private bool IsZero(ExpressionSyntax syntax) => _model.GetConstantValue(Strip(syntax)).Value is 0;

    /// <summary>
    ///     The two texts a <c>string.Compare</c> or <c>string.CompareTo</c> call orders, their paths in the expression tree (static: the
    ///     arguments; instance: the target and the argument), and the comparison argument when there is one; null for any other call.
    /// </summary>
    private TextCompare? TextCompareOperands(InvocationExpressionSyntax invocation)
    {
        if (_model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol { ContainingType.SpecialType: SpecialType.System_String } method)
            return null;
        var arguments = invocation.ArgumentList.Arguments;
        if (method is { Name: "Compare", IsStatic: true } && arguments.Count is 2 or 3 && method.Parameters[0].Type.SpecialType == SpecialType.System_String && method.Parameters[1].Type.SpecialType == SpecialType.System_String)
            return new TextCompare(arguments[0].Expression, arguments[1].Expression, arguments.Count == 3 ? arguments[2].Expression : null, p => $"Captured.Argument({p}, 0)", p => $"Captured.Argument({p}, 1)");
        if (method is { Name: "CompareTo", IsStatic: false } && arguments.Count == 1 && method.Parameters[0].Type.SpecialType == SpecialType.System_String && invocation.Expression is MemberAccessExpressionSyntax target)
            return new TextCompare(target.Expression, arguments[0].Expression, null, p => $"Captured.Target({p})", p => $"Captured.Argument({p}, 0)");
        return null;
    }

    private readonly record struct TextCompare(ExpressionSyntax A, ExpressionSyntax B, ExpressionSyntax? Comparison, System.Func<string, string> APath, System.Func<string, string> BPath);
}
