using System.Linq.Expressions;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     The way C# orders text, as the generator translates it: <c>string.Compare(a, b)</c> or <c>a.CompareTo(b)</c> compared with zero is the
///     relational operator on the two operands; with a <c>StringComparison</c> or the <c>ignoreCase</c> flag, ordinal as written or LOWER on
///     both sides, and a culture's rules refused.
/// </summary>
internal sealed partial class ExpressionTranslator
{
    private bool TryTextOrder(BinaryExpression binary, string op, out string? sql)
    {
        sql = null;
        var flipped = IsZero(binary.Left);
        if ((flipped ? TextCompare(binary.Right) : IsZero(binary.Right) ? TextCompare(binary.Left) : null) is not { } operands)
            return false;

        var ignoreCase = operands.Comparison switch
        {
            null => false,
            _ when DependsOnParameter(operands.Comparison) => throw Unsupported(binary, "the comparison must be a value of the caller's"),
            _ => Captured.Evaluate(operands.Comparison) switch
            {
                bool flag => flag,
                StringComparison.Ordinal => false,
                StringComparison.OrdinalIgnoreCase or StringComparison.InvariantCultureIgnoreCase => true,
                StringComparison other => throw Unsupported(binary, $"StringComparison.{other} compares by a culture's rules, which the database does not apply; use Ordinal or OrdinalIgnoreCase"),
                _ => throw Unsupported(binary, "the comparison must be a StringComparison or a flag"),
            },
        };
        if (flipped)
            op = op switch { "<" => ">", ">" => "<", "<=" => ">=", ">=" => "<=", _ => op };

        _convertedColumn = ConvertedColumnOf(operands.A) ?? ConvertedColumnOf(operands.B);
        var a = Translate(operands.A, false);
        var b = Translate(operands.B, false);
        _convertedColumn = null;
        sql = ignoreCase ? $"LOWER({a}) {op} LOWER({b})" : $"{a} {op} {b}";
        return true;
    }

    private static bool IsZero(Expression node) => Strip(node) is ConstantExpression { Value: 0 };

    /// <summary>The two texts a <c>string.Compare</c> or <c>string.CompareTo</c> call orders, and its comparison argument; null for any other node.</summary>
    private static (Expression A, Expression B, Expression? Comparison)? TextCompare(Expression node)
    {
        if (Strip(node) is not MethodCallExpression { Method.DeclaringType: var type } call || type != typeof(string))
            return null;
        var parameters = call.Method.GetParameters();
        if (call.Method is { Name: "Compare", IsStatic: true } && call.Arguments.Count is 2 or 3 && parameters[0].ParameterType == typeof(string) && parameters[1].ParameterType == typeof(string))
            return (call.Arguments[0], call.Arguments[1], call.Arguments.Count == 3 ? call.Arguments[2] : null);
        if (call is { Method.Name: "CompareTo", Object: { } target } && call.Arguments.Count == 1 && parameters[0].ParameterType == typeof(string))
            return (target, call.Arguments[0], null);
        return null;
    }
}
