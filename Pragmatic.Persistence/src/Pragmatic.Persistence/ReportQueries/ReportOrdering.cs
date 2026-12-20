using System.Linq.Expressions;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     Orders a composed query by a key whose type is known only when the query is: a key part's slot or an aggregate's result. Each type a
///     report key can have is a branch written here, so the generic <c>OrderBy</c> and the lambda's delegate type are the compiler's and nothing
///     is instantiated at runtime.
/// </summary>
internal static class ReportOrdering
{
    /// <summary>
    ///     <paramref name="query" /> ordered by <paramref name="key" />, read on <paramref name="row" />: the first key with <c>OrderBy</c>, the
    ///     next ones with <c>ThenBy</c>.
    /// </summary>
    public static IQueryable<TSource> Apply<TSource>(IQueryable<TSource> query, Expression key, ParameterExpression row, bool descending, bool first)
    {
        var type = key.Type;
        if (type == typeof(string))
            return By<TSource, string>(query, key, row, descending, first);
        if (type == typeof(int))
            return By<TSource, int>(query, key, row, descending, first);
        if (type == typeof(long?))
            return By<TSource, long?>(query, key, row, descending, first);
        if (type == typeof(decimal?))
            return By<TSource, decimal?>(query, key, row, descending, first);
        if (type == typeof(bool?))
            return By<TSource, bool?>(query, key, row, descending, first);
        if (type == typeof(Guid?))
            return By<TSource, Guid?>(query, key, row, descending, first);
        if (type == typeof(DateTime?))
            return By<TSource, DateTime?>(query, key, row, descending, first);
        if (type == typeof(DateTimeOffset?))
            return By<TSource, DateTimeOffset?>(query, key, row, descending, first);
        if (type == typeof(DateOnly?))
            return By<TSource, DateOnly?>(query, key, row, descending, first);
        throw new NotSupportedException($"A report query does not order by a {type.Name}: the generated catalog reads members as string, long?, decimal?, bool?, Guid? or a nullable date.");
    }

    private static IQueryable<TSource> By<TSource, TKey>(IQueryable<TSource> query, Expression key, ParameterExpression row, bool descending, bool first)
    {
        var typed = Expression.Lambda<Func<TSource, TKey>>(key, row);
        if (first)
            return descending ? query.OrderByDescending(typed) : query.OrderBy(typed);
        var ordered = (IOrderedQueryable<TSource>)query;
        return descending ? ordered.ThenByDescending(typed) : ordered.ThenBy(typed);
    }
}
