using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     Builds the predicate of a <see cref="ReportFilter" /> from a member's typed read. Called by the generated catalog with the member's type
///     known at compile time, so every node is built from a typed lambda: the value is read through <see cref="ReportValue{T}" />, and the
///     members and methods come from lambdas the compiler wrote, not from a lookup by name.
/// </summary>
public static class ReportFilters
{
    private static readonly MethodInfo Contains = MethodOf(static (string s) => s.Contains(""));
    private static readonly MethodInfo StartsWith = MethodOf(static (string s) => s.StartsWith(""));

    /// <summary>The predicate <c>read(row) operator value</c>, or why it cannot be built.</summary>
    /// <param name="operator">One of <c>eq</c>, <c>ne</c>, <c>gt</c>, <c>ge</c>, <c>lt</c>, <c>le</c>, <c>contains</c>, <c>startsWith</c>.</param>
    /// <param name="value">The value as JSON; null or a JSON null compares with no value.</param>
    /// <param name="read">The member's read, typed nullable.</param>
    /// <param name="parse">Reads the value as the member's type.</param>
    /// <param name="ordered">Whether the member has an order (<c>gt</c>, <c>ge</c>, <c>lt</c>, <c>le</c>).</param>
    public static ReportComparison<TEntity> Compare<TEntity, T>(
        string @operator, JsonElement? value, Expression<Func<TEntity, T>> read, ReportParse<T> parse, bool ordered)
    {
        Ensure.Ensure.ThrowIfNull(read);
        Ensure.Ensure.ThrowIfNull(parse);

        var body = read.Body;
        var op = (@operator ?? "").Trim().ToLowerInvariant();
        if (value is not { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } element)
        {
            var none = Expression.Constant(default(T), typeof(T));
            return op switch
            {
                "eq" => Built<TEntity>(read, Expression.Equal(body, none)),
                "ne" => Built<TEntity>(read, Expression.NotEqual(body, none)),
                _ => ReportComparison<TEntity>.Refused($"the operator '{@operator}' needs a value"),
            };
        }

        if (!parse(element, out var parsed))
            return ReportComparison<TEntity>.Refused($"the value {element.GetRawText()} is not one the member holds");
        var captured = Captured(parsed);
        var text = typeof(T) == typeof(string);
        return op switch
        {
            "eq" => Built<TEntity>(read, Expression.Equal(body, captured)),
            "ne" => Built<TEntity>(read, Expression.NotEqual(body, captured)),
            "gt" when ordered && !text => Built<TEntity>(read, Expression.GreaterThan(body, captured)),
            "ge" when ordered && !text => Built<TEntity>(read, Expression.GreaterThanOrEqual(body, captured)),
            "lt" when ordered && !text => Built<TEntity>(read, Expression.LessThan(body, captured)),
            "le" when ordered && !text => Built<TEntity>(read, Expression.LessThanOrEqual(body, captured)),
            "contains" when text => Built<TEntity>(read, Expression.Call(body, Contains, captured)),
            "startswith" when text => Built<TEntity>(read, Expression.Call(body, StartsWith, captured)),
            _ => ReportComparison<TEntity>.Refused($"the operator '{@operator}' does not apply to this member"),
        };
    }

    private static ReportComparison<TEntity> Built<TEntity>(LambdaExpression read, Expression condition)
        => new(Expression.Lambda<Func<TEntity, bool>>(condition, read.Parameters), null);

    /// <summary>The value read off a holder, as a captured variable is: a parameter, not text, on every engine.</summary>
    private static MemberExpression Captured<T>(T value)
        => Expression.MakeMemberAccess(Expression.Constant(new ReportValue<T>(value)), ValueMember<T>.Member);

    private static MethodInfo MethodOf(Expression<Func<string, bool>> call) => ((MethodCallExpression)call.Body).Method;

    /// <summary>The holder's member, taken once per type from a lambda the compiler wrote.</summary>
    private static class ValueMember<T>
    {
        public static readonly MemberInfo Member = ((MemberExpression)((Expression<Func<ReportValue<T>, T>>)(static h => h.Value)).Body).Member;
    }
}
