using System.Linq.Expressions;
using Pragmatic.Persistence.Workload;
using Xunit;

namespace Pragmatic.Persistence.Sql.Core.Tests;

/// <summary>
///     The runtime path past one table: a chain handed over as <c>IQueryable&lt;T&gt;</c> correlates a subquery over another root, and reads a
///     predicate combined with <c>Expression.Invoke</c>, as the compiled chain does, to the same statement and the same rows.
/// </summary>
[Collection("databases")]
public class RuntimeOperatorTests(TestDatabases databases)
{
    public static TheoryData<SqlDialect> Dialects => [SqlDialect.Sqlite, SqlDialect.PostgreSql, SqlDialect.SqlServer, SqlDialect.MySql, SqlDialect.Oracle];

    private bool Skip(SqlDialect dialect) => dialect != SqlDialect.Sqlite && databases.DockerUnavailable is not null;

    private static SqlSession Session(SqlDialect dialect) => new(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"), dialect);

    /// <summary>A queryable handed over by another layer: typed IQueryable, so the chain runs on the runtime path.</summary>
    private static IQueryable<T> Across<T>(IQueryable<T> source) => source;

    [Theory]
    [MemberData(nameof(Dialects))]
    public void A_subquery_on_another_root_renders_as_the_compiled_chain(SqlDialect dialect)
    {
        var s = Session(dialect);
        var orders = Across(s.Query<Order>());
        Assert.Equal(
            s.Query<Customer>().Where(c => s.Query<Order>().Any(o => o.CustomerId == c.Id)).ToSql(),
            Across(s.Query<Customer>()).Where(c => orders.Any(o => o.CustomerId == c.Id)).ToSql());
        Assert.Equal(
            s.Query<Customer>().Where(c => s.Query<Order>().Where(o => o.CustomerId == c.Id).Count(o => o.Customer!.Country == c.Country) > 5).ToSql(),
            Across(s.Query<Customer>()).Where(c => orders.Where(o => o.CustomerId == c.Id).Count(o => o.Customer!.Country == c.Country) > 5).ToSql());
        Assert.Equal(
            s.Query<Customer>().Where(c => s.Query<Order>().Select(o => o.CustomerId).Contains(c.Id)).ToSql(),
            Across(s.Query<Customer>()).Where(c => orders.Select(o => o.CustomerId).Contains(c.Id)).ToSql());
        // The source filtered by the layer that handed it over: its step first, inside the subquery.
        var open = Across(s.Query<Order>()).Where(o => !o.IsDeleted);
        Assert.Equal(
            s.Query<Customer>().Where(c => s.Query<Order>().Where(o => !o.IsDeleted).Any(o => o.CustomerId == c.Id)).ToSql(),
            Across(s.Query<Customer>()).Where(c => open.Any(o => o.CustomerId == c.Id)).ToSql());
    }

    [Fact]
    public void All_over_another_root_is_not_exists_of_the_rows_that_fail()
    {
        var s = Session(SqlDialect.PostgreSql);
        var orders = Across(s.Query<Order>());
        Assert.EndsWith(
            "WHERE (NOT EXISTS (SELECT 1 FROM \"Orders\" s1 WHERE (s1.\"CustomerId\" = t.\"Id\") AND (NOT (s1.\"Total\" > @p0))))",
            Across(s.Query<Customer>()).Where(c => orders.Where(o => o.CustomerId == c.Id).All(o => o.Total > 10m)).ToSql(),
            StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public void An_invoked_predicate_renders_as_the_predicate_written_in_place(SqlDialect dialect)
    {
        var s = Session(dialect);
        Expression<Func<Order, bool>> open = o => o.Status == OrderStatus.Open;
        Expression<Func<Order, bool>> large = o => o.Total > 100m;
        var row = Expression.Parameter(typeof(Order), "o");
        var either = Expression.Lambda<Func<Order, bool>>(Expression.OrElse(Expression.Invoke(open, row), Expression.Invoke(large, row)), row);
        Assert.Equal(
            s.Query<Order>().Where(o => o.Status == OrderStatus.Open || o.Total > 100m).ToSql(),
            Across(s.Query<Order>()).Where(either).ToSql());
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task Subqueries_and_invoked_predicates_read_what_the_seed_holds(SqlDialect dialect)
    {
        if (Skip(dialect))
            return;
        var seed = databases.Seed;
        using var session = databases.Session(dialect);
        var orders = Across(session.Query<Order>());
        var customers = Across(session.Query<Customer>());

        var withOpen = seed.Customers.Where(c => seed.Orders.Any(o => o.CustomerId == c.Id && o.Status == OrderStatus.Open)).Select(c => c.Id).Order().ToList();
        var open = orders.Where(o => o.Status == OrderStatus.Open);
        Assert.Equal(withOpen, (await customers.Where(c => open.Any(o => o.CustomerId == c.Id)).Select(c => c.Id).ToListAsync()).Order());

        var allLarge = seed.Customers.Count(c => seed.Orders.Where(o => o.CustomerId == c.Id).All(o => o.Total > 50m));
        Assert.Equal(allLarge, await customers.CountAsync(c => orders.Where(o => o.CustomerId == c.Id).All(o => o.Total > 50m)));

        var busy = seed.Customers.Count(c => seed.Orders.Count(o => o.CustomerId == c.Id) > 3);
        Assert.Equal(busy, await customers.CountAsync(c => orders.Count(o => o.CustomerId == c.Id) > 3));

        // An invoked predicate with a captured value, twice: the second call reuses the cached shape and must read its own value.
        foreach (var threshold in new[] { 100m, 500m })
        {
            Expression<Func<Order, bool>> large = o => o.Total > threshold;
            var row = Expression.Parameter(typeof(Order), "o");
            var invoked = Expression.Lambda<Func<Order, bool>>(Expression.Invoke(large, row), row);
            Assert.Equal(seed.Orders.Count(o => o.Total > threshold), await orders.CountAsync(invoked));
        }
    }
}
