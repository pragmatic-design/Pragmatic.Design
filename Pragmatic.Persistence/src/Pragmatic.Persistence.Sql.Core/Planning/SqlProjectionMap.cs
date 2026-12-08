using System.Collections.Concurrent;
using System.Data.Common;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace Pragmatic.Persistence.Sql.Planning;

/// <summary>
///     A declared projection the runtime path can materialise: the DTO's columns (fragments, with the joins
///     they need) and the generated reader. Registered by the generator for every DTO marked
///     <c>[MapFrom&lt;TEntity&gt;]</c>; a runtime <c>Select</c> into that DTO uses it instead of the tree's
///     member assignments, which it could not run without compiling.
/// </summary>
public abstract class SqlProjectionMap
{
    private static readonly ConcurrentDictionary<(Type Source, Type Result), SqlProjectionMap> s_byPair = new();

    // Weak: a lambda is built at every call of the method that writes it, and its entry goes with it.
    private static readonly ConditionalWeakTable<LambdaExpression, SqlProjectionMap> s_bySelector = new();

    private static int s_ids;

    protected SqlProjectionMap(Type source, Type result, string[] columns, string[] joins, Func<DbDataReader, SqlDialect, object?> readBoxed)
    {
        Source = source;
        Result = result;
        Columns = columns;
        Joins = joins;
        ReadBoxed = readBoxed;
    }

    /// <summary>The map's identity in a runtime chain's shape key: a lambda the generator saw is shaped by the projection registered for it, not by its tree.</summary>
    internal int Id { get; } = Interlocked.Increment(ref s_ids);

    /// <summary>The reader, boxed: the runtime path knows the result type only as a <see cref="Type" />.</summary>
    public Func<DbDataReader, SqlDialect, object?> ReadBoxed { get; }

    public Type Source { get; }

    public Type Result { get; }

    /// <summary>The column fragments, in reader order (<c>t."Id"</c>, <c>j_Customer."Name"</c>); an aggregate over a collection is a correlated subquery.</summary>
    public string[] Columns { get; }

    /// <summary>
    ///     The column fragments per dialect, in the order of <see cref="SqlDialects.All" />, when one renders differently on each (a nested list is a
    ///     native array on PostgreSQL, a JSON array elsewhere); null when <see cref="Columns" /> holds for every dialect.
    /// </summary>
    public string[][]? DialectColumns { get; init; }

    /// <summary>The column fragments the statement for <paramref name="dialect" /> selects.</summary>
    public string[] ColumnsFor(SqlDialect dialect) => DialectColumns?[(int)dialect] ?? Columns;

    public string[] Joins { get; }

    /// <summary>The DTO's collection members (<c>List&lt;TChildDto&gt;</c>): each a companion statement in the same command, loaded on the parent key the DTO reads.</summary>
    public SqlProjectedCollection[] Collections { get; init; } = [];

    public static SqlProjectionMap? For(Type source, Type result) => s_byPair.TryGetValue((source, result), out var map) ? map : null;

    /// <summary>The projection the generator saw for this very lambda, recorded by <see cref="Seen{TSelector}" />; null for a lambda nobody saw (built at runtime).</summary>
    public static SqlProjectionMap? For(LambdaExpression selector) => s_bySelector.TryGetValue(selector, out var map) ? map : null;

    /// <summary>
    ///     Records <paramref name="map" /> for <paramref name="selector" /> and returns the selector: the interceptor of a <c>Select</c> written on an
    ///     <c>IQueryable&lt;T&gt;</c> of an entity passes its lambda through here, so the runtime path finds the columns and the reader the generator
    ///     wrote for it when the same lambda object reaches the tree. Keyed by the object, not by the result type: two lambdas into one DTO are two projections.
    /// </summary>
    public static TSelector Seen<TSelector>(TSelector selector, SqlProjectionMap map) where TSelector : LambdaExpression
    {
        s_bySelector.AddOrUpdate(selector, map);
        return selector;
    }

    protected static void Add(SqlProjectionMap map) => s_byPair[(map.Source, map.Result)] = map;
}
