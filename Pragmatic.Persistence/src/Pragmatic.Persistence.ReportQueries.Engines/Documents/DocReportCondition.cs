using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Pragmatic.Persistence.Documents.Conversion;
using Pragmatic.Persistence.Documents.Mongo.Bson;

namespace Pragmatic.Persistence.ReportQueries.Engines.Documents;

/// <summary>
///     A report filter as the documents engine writes it: the field, the operator and the value. A filter is a predicate built by
///     <see cref="ReportFilters" /> over the catalog's read of a member (a comparison, or <c>Contains</c>/<c>StartsWith</c> on text) with the
///     value captured in a <see cref="ReportValue{T}" />: that is the only shape read here, and anything else is no condition at all.
/// </summary>
internal sealed record DocReportCondition(string Path, ExpressionType? Operator, string? Text, object? Value)
{
    /// <summary>The condition <paramref name="filter" /> states; null when it is not one a report filter builds.</summary>
    public static DocReportCondition? Of(LambdaExpression filter)
    {
        switch (filter.Body)
        {
            case BinaryExpression { NodeType: ExpressionType.Equal or ExpressionType.NotEqual or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual or ExpressionType.LessThan or ExpressionType.LessThanOrEqual } binary
                when DocReportPath.Of(binary.Left) is { } path && ValueOf(binary.Right, out var value):
                return new DocReportCondition(path, binary.NodeType, null, value);
            case MethodCallExpression { Method.Name: "Contains" or "StartsWith", Object: { } target, Arguments.Count: 1 } call
                when DocReportPath.Of(target) is { } path && ValueOf(call.Arguments[0], out var text) && text is string value:
                return new DocReportCondition(path, null, call.Method.Name, value);
            default:
                return null;
        }
    }

    /// <summary>Writes the condition as one element of a <c>$match</c> document.</summary>
    public void Write(BsonWriter w)
    {
        if (Text is not null)
        {
            var escaped = Regex.Escape((string)Value!);
            w.WriteRegularExpression(Path, Text == "StartsWith" ? "^" + escaped : escaped, "");
            return;
        }

        if (Operator == ExpressionType.Equal)
        {
            WriteValue(w, Path, Value);
            return;
        }

        w.StartDocument(Path);
        WriteValue(w, Operator switch
        {
            ExpressionType.NotEqual => "$ne",
            ExpressionType.GreaterThan => "$gt",
            ExpressionType.GreaterThanOrEqual => "$gte",
            ExpressionType.LessThan => "$lt",
            _ => "$lte",
        }, Value);
        w.EndDocument();
    }

    // The catalog parses a filter's value into the member's read type, so these are the types a report value holds: an integer or an enum is a
    // long (compared with the stored int32 as a number), a date part the member's own type, written as the entity's mapping writes it.
    private static void WriteValue(BsonWriter w, string name, object? value)
    {
        switch (value)
        {
            case null: w.WriteNull(name); break;
            case string text: DocValues.Write(w, name, text); break;
            case long number: DocValues.Write(w, name, number); break;
            case decimal number: DocValues.Write(w, name, number); break;
            case bool flag: DocValues.Write(w, name, flag); break;
            case Guid id: DocValues.Write(w, name, id); break;
            case DateTimeOffset instant: DocValues.Write(w, name, instant); break;
            case DateTime instant: DocValues.Write(w, name, instant); break;
            case DateOnly day: DocValues.Write(w, name, day); break;
            default: throw new NotSupportedException($"A report filter on '{name}' holds a {value.GetType().Name}, which the documents engine does not write.");
        }
    }

    private static bool ValueOf(Expression expression, out object? value)
    {
        switch (Unconverted(expression))
        {
            case ConstantExpression { Value: null }:
                value = null;
                return true;
            case MemberExpression { Expression: ConstantExpression { Value: IReportValue held } }:
                value = held.Boxed;
                return true;
            default:
                value = null;
                return false;
        }
    }

    private static Expression Unconverted(Expression expression)
        => expression is UnaryExpression { NodeType: ExpressionType.Convert } convert ? Unconverted(convert.Operand) : expression;
}
