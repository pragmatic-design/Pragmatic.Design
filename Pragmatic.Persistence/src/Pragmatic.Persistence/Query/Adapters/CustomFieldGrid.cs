using System.Globalization;
using System.Linq.Expressions;
using System.Text.Json;
using Pragmatic.Persistence.CustomFields;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.Query.Adapters;

/// <summary>
///     The clauses and sorts a generated grid adapter of a <c>[HasCustomFields]</c> entity builds for a field named <c>customFields.&lt;id&gt;</c>
///     (#1135): a read of <see cref="JsonKeyReads" /> on the entity's values column, typed by the field's definition, its id and value captured so
///     every engine passes them as parameters. A row without the field reads null: it matches <c>= null</c>, and sorts where the database puts
///     NULL.
/// </summary>
/// <typeparam name="T">The entity.</typeparam>
/// <param name="member">The values column's member, as the engines name it in an ordering.</param>
/// <param name="column">The values column, as an expression.</param>
public sealed class CustomFieldGrid<T>(string member, Expression<Func<T, CustomFieldValues>> column)
    where T : class
{
    /// <summary>
    ///     The clause <c>[field, op, value]</c> on a custom field of <paramref name="fields" />; a field not among them is refused as unknown, an
    ///     operator the field's kind has no meaning for as unsupported, a value of another kind as unusable.
    /// </summary>
    public Expression<Func<T, bool>> Filter(CustomFieldColumns fields, string field, string? op, object? value)
    {
        Ensure.Ensure.ThrowIfNull(fields);
        if (fields.Find(field) is not { } definition || CustomFieldColumns.ReadOf(definition.Kind) is not { } kind)
            throw new GridFieldRejectedException(field, GridFieldRejection.Unknown);
        var (id, path) = (definition.FieldId, JsonKeyReads.PathOf(definition.FieldId));
        var normalized = op?.ToLowerInvariant();
        var given = Unwrap(value);
        if (given is null)
        {
            // Through the field's own read: a database reads a number at a key as text too, so only the kind's read is null exactly where the key is missing.
            var missing = normalized switch
            {
                "=" or "==" or "equals" => true,
                "<>" or "!=" or "notequals" => false,
                _ => throw Unusable(field),
            };
            return kind switch
            {
                JsonKeyKind.Number => missing ? On(v => JsonKeyReads.Number(v, id, path) == null) : On(v => JsonKeyReads.Number(v, id, path) != null),
                JsonKeyKind.Boolean => missing ? On(v => JsonKeyReads.Boolean(v, id, path) == null) : On(v => JsonKeyReads.Boolean(v, id, path) != null),
                _ => missing ? On(v => JsonKeyReads.Text(v, id, path) == null) : On(v => JsonKeyReads.Text(v, id, path) != null),
            };
        }

        return kind switch
        {
            JsonKeyKind.Number => NumberClause(field, normalized, given is double number ? number : throw Unusable(field), id, path),
            JsonKeyKind.Boolean => BooleanClause(field, normalized, given is bool flag ? flag : throw Unusable(field), id, path),
            _ => TextClause(field, normalized, given as string ?? throw Unusable(field), definition.Kind == CustomFieldKind.Date, id, path),
        };
    }

    /// <summary><paramref name="ordering" />, then the custom field <paramref name="selector" /> names; unchanged when it names none of <paramref name="fields" />.</summary>
    public Ordering<T> Then(Ordering<T> ordering, CustomFieldColumns fields, string selector, bool descending)
    {
        Ensure.Ensure.ThrowIfNull(ordering);
        Ensure.Ensure.ThrowIfNull(fields);
        if (fields.Find(selector) is not { } definition || CustomFieldColumns.ReadOf(definition.Kind) is not { } kind)
            return ordering;
        var (id, path) = (definition.FieldId, JsonKeyReads.PathOf(definition.FieldId));
        return kind switch
        {
            JsonKeyKind.Number => ordering.Then(member, id, kind, On(v => JsonKeyReads.Number(v, id, path)), descending),
            JsonKeyKind.Boolean => ordering.Then(member, id, kind, On(v => JsonKeyReads.Boolean(v, id, path)), descending),
            _ => ordering.Then(member, id, kind, On(v => JsonKeyReads.Text(v, id, path)), descending),
        };
    }

    /// <summary>
    ///     <paramref name="query" /> sorted by the custom field <paramref name="selector" /> names, an <c>OrderBy</c> when <paramref name="first" />,
    ///     else a <c>ThenBy</c>; unchanged when it names none of <paramref name="fields" />.
    /// </summary>
    public IQueryable<T> Sort(IQueryable<T> query, CustomFieldColumns fields, string selector, bool descending, bool first)
    {
        Ensure.Ensure.ThrowIfNull(query);
        Ensure.Ensure.ThrowIfNull(fields);
        if (fields.Find(selector) is not { } definition || CustomFieldColumns.ReadOf(definition.Kind) is not { } kind)
            return query;
        var (id, path) = (definition.FieldId, JsonKeyReads.PathOf(definition.FieldId));
        return kind switch
        {
            JsonKeyKind.Number => Sorted(query, On(v => JsonKeyReads.Number(v, id, path)), descending, first),
            JsonKeyKind.Boolean => Sorted(query, On(v => JsonKeyReads.Boolean(v, id, path)), descending, first),
            _ => Sorted(query, On(v => JsonKeyReads.Text(v, id, path)), descending, first),
        };
    }

    private static IQueryable<T> Sorted<TKey>(IQueryable<T> query, Expression<Func<T, TKey>> key, bool descending, bool first)
        => first
            ? descending ? query.OrderByDescending(key) : query.OrderBy(key)
            : descending ? ((IOrderedQueryable<T>)query).ThenByDescending(key) : ((IOrderedQueryable<T>)query).ThenBy(key);

    private Expression<Func<T, bool>> NumberClause(string field, string? op, double number, string id, string path) => op switch
    {
        "=" or "==" or "equals" => On(v => JsonKeyReads.Number(v, id, path) == number),
        "<>" or "!=" or "notequals" => On(v => JsonKeyReads.Number(v, id, path) != number),
        ">" or "gt" => On(v => JsonKeyReads.Number(v, id, path) > number),
        ">=" or "gte" => On(v => JsonKeyReads.Number(v, id, path) >= number),
        "<" or "lt" => On(v => JsonKeyReads.Number(v, id, path) < number),
        "<=" or "lte" => On(v => JsonKeyReads.Number(v, id, path) <= number),
        _ => throw Unsupported(field, op),
    };

    private Expression<Func<T, bool>> BooleanClause(string field, string? op, bool flag, string id, string path) => op switch
    {
        "=" or "==" or "equals" => On(v => JsonKeyReads.Boolean(v, id, path) == flag),
        "<>" or "!=" or "notequals" => On(v => JsonKeyReads.Boolean(v, id, path) != flag),
        _ => throw Unsupported(field, op),
    };

    /// <summary>A text, a choice's key, a link; a date compares in order too, its <c>yyyy-MM-dd</c> ordering as its text does.</summary>
    private Expression<Func<T, bool>> TextClause(string field, string? op, string text, bool ordered, string id, string path) => op switch
    {
        "=" or "==" or "equals" => On(v => JsonKeyReads.Text(v, id, path) == text),
        "<>" or "!=" or "notequals" => On(v => JsonKeyReads.Text(v, id, path) != text),
        "contains" => On(v => JsonKeyReads.Text(v, id, path) != null && JsonKeyReads.Text(v, id, path)!.Contains(text)),
        "notcontains" => On(v => JsonKeyReads.Text(v, id, path) == null || !JsonKeyReads.Text(v, id, path)!.Contains(text)),
        "startswith" => On(v => JsonKeyReads.Text(v, id, path) != null && JsonKeyReads.Text(v, id, path)!.StartsWith(text)),
        "endswith" => On(v => JsonKeyReads.Text(v, id, path) != null && JsonKeyReads.Text(v, id, path)!.EndsWith(text)),
        ">" or "gt" when ordered => On(v => string.Compare(JsonKeyReads.Text(v, id, path), text) > 0),
        ">=" or "gte" when ordered => On(v => string.Compare(JsonKeyReads.Text(v, id, path), text) >= 0),
        "<" or "lt" when ordered => On(v => string.Compare(JsonKeyReads.Text(v, id, path), text) < 0),
        "<=" or "lte" when ordered => On(v => string.Compare(JsonKeyReads.Text(v, id, path), text) <= 0),
        _ => throw Unsupported(field, op),
    };

    /// <summary><paramref name="read" /> on the entity's values column: the column's body where <paramref name="read" /> has its parameter.</summary>
    private Expression<Func<T, TResult>> On<TResult>(Expression<Func<CustomFieldValues, TResult>> read)
        => Expression.Lambda<Func<T, TResult>>(new Substitution(read.Parameters[0], column.Body).Visit(read.Body), column.Parameters);

    /// <summary>A grid's value as the clause compares it: text, a number as double, a boolean; null for a null.</summary>
    private static object? Unwrap(object? value) => value switch
    {
        JsonElement { ValueKind: JsonValueKind.String } json => json.GetString(),
        JsonElement { ValueKind: JsonValueKind.Number } json => json.GetDouble(),
        JsonElement { ValueKind: JsonValueKind.True } => true,
        JsonElement { ValueKind: JsonValueKind.False } => false,
        JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
        JsonElement json => json,
        int or long or short or byte or float or decimal => Convert.ToDouble(value, CultureInfo.InvariantCulture),
        _ => value,
    };

    private static GridFilterRejectedException Unusable(string field) => new(field, GridFilterRejection.UnusableValue);

    private static GridFilterRejectedException Unsupported(string field, string? op) => new(field, GridFilterRejection.UnsupportedOperator, op);

    private sealed class Substitution(ParameterExpression parameter, Expression body) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == parameter ? body : base.VisitParameter(node);
    }
}
