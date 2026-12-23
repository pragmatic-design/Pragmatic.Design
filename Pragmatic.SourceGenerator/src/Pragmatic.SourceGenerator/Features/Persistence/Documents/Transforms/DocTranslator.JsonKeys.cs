using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Pragmatic.SourceGenerator.Features.Persistence.Documents.Transforms;

/// <summary>
///     A custom field's read (#1149): <c>JsonKeyReads.Text/Number/Boolean(e.CustomFields, key, path)</c>, the field under the values field whose
///     name is <c>key</c>, a value known at runtime (the JSON path is the Sql engine's and is not read). Compared with a value, matched with
///     Contains, StartsWith, EndsWith, or ordered through <c>string.Compare(read, text) op 0</c>, which both stores compare by code point as a
///     <c>yyyy-MM-dd</c> date needs. A number read matches the numbers stored at the key, a text read the strings, a boolean read the booleans:
///     each store compares a value only with values of its own type.
/// </summary>
internal sealed partial class DocTranslator
{
    private const string JsonKeyReadsType = "Pragmatic.Persistence.Expressions.JsonKeyReads";

    /// <summary>
    ///     A read of a key of a JSON object field: true when <paramref name="expression" /> is one, with the field's path, the key's value and the
    ///     read's name (<c>Text</c>, <c>Number</c>, <c>Boolean</c>); the path null and <see cref="Failed" /> set when it cannot be translated.
    /// </summary>
    private bool KeyedRead(ExpressionSyntax expression, out string? path, out DocValue? key, out string read)
    {
        (path, key, read) = (null, null, "");
        while (expression is ParenthesizedExpressionSyntax paren)
            expression = paren.Expression;
        if (Unsuppressed(expression) is not InvocationExpressionSyntax { ArgumentList.Arguments.Count: 3 } invocation
            || _model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol { IsStatic: true } method || method.ContainingType.ToDisplayString() != JsonKeyReadsType)
            return false;
        read = method.Name;
        var arguments = invocation.ArgumentList.Arguments;
        if (Path(arguments[0].Expression, out var field) is not { } valuesPath || field?.Kind != DocKind.JsonObject)
        {
            Fail(invocation, $"JsonKeyReads.{read} reads a key of a custom field values field of the document");
            return true;
        }

        key = Value(arguments[1].Expression, null);
        path = key is null ? null : valuesPath;
        return true;
    }

    /// <summary>
    ///     A comparison with a custom field's read on one side, or <c>string.Compare(a, b) op 0</c> on a text field or a read; false when the
    ///     comparison is neither.
    /// </summary>
    private bool KeyedComparison(BinaryExpressionSyntax comparison, string op, out DocCondition? condition)
    {
        condition = null;
        if (StringCompare(comparison.Left) is { } left && IsZero(comparison.Right))
            return Ordered(comparison, left.Target, left.Value, left.Flipped ? Flip(op) : op, out condition);
        if (StringCompare(comparison.Right) is { } right && IsZero(comparison.Left))
            return Ordered(comparison, right.Target, right.Value, right.Flipped ? op : Flip(op), out condition);

        var (side, valueSide, flipped) = KeyedRead(comparison.Left, out var path, out var key, out _) ? (comparison.Left, comparison.Right, false)
            : KeyedRead(comparison.Right, out path, out key, out _) ? (comparison.Right, comparison.Left, true)
            : (null, null, false);
        if (side is null)
            return false;
        if (path is null || key is null)
            return true; // reported
        if (Value(valueSide!, null) is not { } value)
            return true;
        if (value.IsNull && op is not ("$eq" or "$ne"))
        {
            condition = Fail(comparison, "null is compared with == or !=");
            return true;
        }

        condition = new DocCondition.Compare(path, flipped ? Flip(op) : op, value, key);
        return true;
    }

    /// <summary>
    ///     <c>JsonKeyReads.Text(e.CustomFields, key, path)!.Contains(text)</c>, StartsWith, EndsWith: a match on the field under the values field; false
    ///     when <paramref name="receiver" /> is not a custom field's read.
    /// </summary>
    private bool KeyedMatch(InvocationExpressionSyntax invocation, ExpressionSyntax receiver, string name, out DocCondition? condition)
    {
        condition = null;
        if (!KeyedRead(receiver, out var path, out var key, out var read))
            return false;
        if (path is null || key is null)
            return true; // reported
        if (read != "Text" || invocation.ArgumentList.Arguments.Count != 1)
        {
            condition = Fail(invocation, $"{name} is called on a custom field's text read, with the text alone");
            return true;
        }

        if (Value(invocation.ArgumentList.Arguments[0].Expression, null) is { } text)
            condition = new DocCondition.Match(path, text, start: name == "StartsWith", end: name == "EndsWith", key: key);
        return true;
    }

    /// <summary><c>string.Compare(target, value) op 0</c> as <c>target op value</c>, the target a string field or a custom field's text read.</summary>
    private bool Ordered(BinaryExpressionSyntax comparison, ExpressionSyntax target, ExpressionSyntax valueSide, string op, out DocCondition? condition)
    {
        condition = null;
        DocField? field = null;
        DocValue? key = null;
        if (!KeyedRead(target, out var path, out key, out var read))
        {
            path = Path(target, out field);
            if (path is null || field?.Kind != DocKind.String)
            {
                condition = Fail(comparison, "string.Compare orders a string field, or a custom field's text, against a value");
                return true;
            }
        }
        else if (path is null)
        {
            return true; // reported
        }
        else if (read != "Text")
        {
            condition = Fail(comparison, "string.Compare orders a custom field's text read (JsonKeyReads.Text)");
            return true;
        }

        if (Value(valueSide, field) is not { } value)
            return true;
        condition = value.IsNull
            ? Fail(comparison, "string.Compare orders against a text, not null")
            : new DocCondition.Compare(path, op, value, key);
        return true;
    }

    /// <summary><c>string.Compare(a, b)</c> with a field (or a read) on one side: that side, the other, and whether the field is the second.</summary>
    private (ExpressionSyntax Target, ExpressionSyntax Value, bool Flipped)? StringCompare(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax paren)
            expression = paren.Expression;
        if (expression is not InvocationExpressionSyntax { ArgumentList.Arguments.Count: 2 } invocation
            || _model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol { Name: "Compare", IsStatic: true, ContainingType.SpecialType: SpecialType.System_String })
            return null;
        var (first, second) = (invocation.ArgumentList.Arguments[0].Expression, invocation.ArgumentList.Arguments[1].Expression);
        return ReadsTheDocument(second) && !ReadsTheDocument(first) ? (second, first, true) : (first, second, false);
    }

    /// <summary>True when <paramref name="expression" /> reads the lambda's parameter: a field, or a read of one.</summary>
    private bool ReadsTheDocument(ExpressionSyntax expression)
    {
        foreach (var identifier in expression.DescendantNodesAndSelf())
        {
            if (identifier is IdentifierNameSyntax name && SymbolEqualityComparer.Default.Equals(_model.GetSymbolInfo(name).Symbol, _parameter))
                return true;
        }

        return false;
    }

    private bool IsZero(ExpressionSyntax expression) => _model.GetConstantValue(expression) is { HasValue: true, Value: 0 };
}
