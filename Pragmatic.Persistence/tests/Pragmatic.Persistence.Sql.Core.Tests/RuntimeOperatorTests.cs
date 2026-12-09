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
    public void A_join_renders_as_the_compiled_chain(SqlDialect dialect)
    {
        var s = Session(dialect);
        Assert.Equal(
            s.Query<Order>().Where(o => !o.IsDeleted).Join(s.Query<Customer>(), o => o.CustomerId, c => c.Id, (o, c) => new { o.Number, c.Name, c.Country }).ToSql(),
            Across(s.Query<Order>()).Where(o => !o.IsDeleted).Join(Across(s.Query<Customer>()), o => o.CustomerId, c => c.Id, (o, c) => new { o.Number, c.Name, c.Country }).ToSql());
        // The other chain's filter in the ON clause, a filter and an ordering on the result's members after the join.
        var italian = Across(s.Query<Customer>()).Where(c => c.Country == "IT");
        Assert.Equal(
            s.Query<Order>().Join(s.Query<Customer>().Where(c => c.Country == "IT"), o => o.CustomerId, c => c.Id, (o, c) => new { o.Number, c.Name }).Where(x => x.Number != "").OrderBy(x => x.Name).ToSql(),
            Across(s.Query<Order>()).Join(italian, o => o.CustomerId, c => c.Id, (o, c) => new { o.Number, c.Name }).Where(x => x.Number != "").OrderBy(x => x.Name).ToSql());
        Assert.Equal(
            s.Query<Customer>().LeftJoin(s.Query<Order>(), c => c.Id, o => o.CustomerId, (c, o) => new { c.Name, Number = o.Number }).ToSql(),
            Across(s.Query<Customer>()).LeftJoin(Across(s.Query<Order>()), c => c.Id, o => o.CustomerId, (c, o) => new { c.Name, Number = o!.Number }).ToSql());
        // The inner row tested for null: its key, null only when no row matched.
        Assert.Equal(
            s.Query<Customer>().LeftJoin(s.Query<Order>(), c => c.Id, o => o.CustomerId, (c, o) => new { c.Name, Number = o == null ? null : o.Number }).ToSql(),
            Across(s.Query<Customer>()).LeftJoin(Across(s.Query<Order>()), c => c.Id, o => o.CustomerId, (c, o) => new { c.Name, Number = o == null ? null : o.Number }).ToSql());
        // RIGHT: this chain's filter moves into the ON clause, the other chain's stays in the WHERE.
        Assert.Equal(
            s.Query<Order>().Where(o => o.Total > 5m).RightJoin(s.Query<Customer>().Where(c => c.Country == "IT"), o => o.CustomerId, c => c.Id, (o, c) => new { Number = o.Number, c.Name }).ToSql(),
            Across(s.Query<Order>()).Where(o => o.Total > 5m).RightJoin(italian, o => o.CustomerId, c => c.Id, (o, c) => new { Number = o!.Number, c.Name }).ToSql());
        Assert.Equal(
            s.Query<Order>().Join(s.Query<Customer>(), o => new { o.CustomerId, o.Number }, c => new { CustomerId = c.Id, Number = c.Name }, (o, c) => new { o.Total, c.Country }).ToSql(),
            Across(s.Query<Order>()).Join(Across(s.Query<Customer>()), o => new { o.CustomerId, o.Number }, c => new { CustomerId = c.Id, Number = c.Name }, (o, c) => new { o.Total, c.Country }).ToSql());
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public void A_select_many_renders_as_the_compiled_chain(SqlDialect dialect)
    {
        var s = Session(dialect);
        Assert.Equal(
            s.Query<Customer>().SelectMany(c => c.Orders, (c, o) => new { c.Name, o.Number }).ToSql(),
            Across(s.Query<Customer>()).SelectMany(c => c.Orders, (c, o) => new { c.Name, o.Number }).ToSql());
        Assert.Equal(
            s.Query<Customer>().SelectMany(c => c.Orders.DefaultIfEmpty(), (c, o) => new { c.Name, Number = o!.Number }).ToSql(),
            Across(s.Query<Customer>()).SelectMany(c => c.Orders.DefaultIfEmpty(), (c, o) => new { c.Name, Number = o!.Number }).ToSql());
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public void A_group_join_flattened_renders_as_the_compiled_chain(SqlDialect dialect)
    {
        var s = Session(dialect);
        // The GroupJoin with DefaultIfEmpty is the LEFT JOIN; the other chain's filter in the ON clause.
        Assert.Equal(
            s.Query<Customer>().GroupJoin(s.Query<Order>().Where(o => o.Total > 5m), c => c.Id, o => o.CustomerId, (c, os) => new { c, os }).SelectMany(x => x.os.DefaultIfEmpty(), (x, o) => new { x.c.Name, Number = o!.Number }).ToSql(),
            Across(s.Query<Customer>()).GroupJoin(Across(s.Query<Order>()).Where(o => o.Total > 5m), c => c.Id, o => o.CustomerId, (c, os) => new { c, os })
                .SelectMany(x => x.os.DefaultIfEmpty(), (x, o) => new { x.c.Name, Number = o!.Number }).ToSql());
        Assert.Equal(
            s.Query<Customer>().LeftJoin(s.Query<Order>(), c => c.Id, o => o.CustomerId, (c, o) => new { c.Name, Number = o.Number }).ToSql(),
            Across(s.Query<Customer>()).GroupJoin(Across(s.Query<Order>()), c => c.Id, o => o.CustomerId, (c, os) => new { c, os })
                .SelectMany(x => x.os.DefaultIfEmpty(), (x, o) => new { x.c.Name, Number = o!.Number }).ToSql());
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task A_join_reads_what_the_seed_holds(SqlDialect dialect)
    {
        if (Skip(dialect))
            return;
        var seed = databases.Seed;
        using var session = databases.Session(dialect);
        var orders = Across(session.Query<Order>());
        var customers = Across(session.Query<Customer>());

        var joined = seed.Orders.Where(o => o.Total > 50m).Join(seed.Customers, o => o.CustomerId, c => c.Id, (o, c) => (o.Number, c.Name)).OrderBy(x => x.Number).ToList();
        var read = await orders.Where(o => o.Total > 50m).Join(customers, o => o.CustomerId, c => c.Id, (o, c) => new { o.Number, c.Name }).OrderBy(x => x.Number).ToListAsync();
        Assert.Equal(joined, read.Select(x => (x.Number, x.Name)));

        var someCountry = seed.Customers[0].Country;
        var left = seed.Customers.Select(c => (c.Id, Orders: seed.Orders.Count(o => o.CustomerId == c.Id && o.Total > 100m))).Sum(x => Math.Max(x.Orders, 1));
        Assert.Equal(left, await customers.LeftJoin(orders.Where(o => o.Total > 100m), c => c.Id, o => o.CustomerId, (c, o) => new { c.Id, Number = o!.Number }).CountAsync());
        var unmatched = seed.Customers.Count(c => !seed.Orders.Any(o => o.CustomerId == c.Id && o.Total > 100m));
        Assert.Equal(unmatched, (await customers.LeftJoin(orders.Where(o => o.Total > 100m), c => c.Id, o => o.CustomerId, (c, o) => new { c.Id, Number = o!.Number }).ToListAsync()).Count(x => x.Number is null));
        // The same LEFT join written as a GroupJoin the SelectMany flattens with DefaultIfEmpty.
        var grouped = await customers.GroupJoin(orders.Where(o => o.Total > 100m), c => c.Id, o => o.CustomerId, (c, os) => new { c, os })
            .SelectMany(x => x.os.DefaultIfEmpty(), (x, o) => new { x.c.Id, Number = o!.Number }).ToListAsync();
        Assert.Equal(left, grouped.Count);
        Assert.Equal(unmatched, grouped.Count(x => x.Number is null));

        var right = seed.Customers.Where(c => c.Country == someCountry).Sum(c => Math.Max(seed.Orders.Count(o => o.CustomerId == c.Id && o.Total > 5m), 1));
        Assert.Equal(right, await orders.Where(o => o.Total > 5m).RightJoin(customers.Where(c => c.Country == someCountry), o => o.CustomerId, c => c.Id, (o, c) => new { Number = o!.Number, c.Name }).CountAsync());

        var flattened = seed.Customers.SelectMany(c => seed.Orders.Where(o => o.CustomerId == c.Id), (c, o) => o.Id).Order().ToList();
        Assert.Equal(flattened, (await customers.SelectMany(c => c.Orders, (c, o) => new { c.Name, o.Id }).ToListAsync()).Select(x => x.Id).Order());
        var withEmpty = seed.Customers.Sum(c => Math.Max(seed.Orders.Count(o => o.CustomerId == c.Id), 1));
        Assert.Equal(withEmpty, await customers.SelectMany(c => c.Orders.DefaultIfEmpty(), (c, o) => new { c.Name, Number = o!.Number }).CountAsync());
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public void A_group_renders_as_the_compiled_chain(SqlDialect dialect)
    {
        var s = Session(dialect);
        Assert.Equal(
            s.Query<Order>().GroupBy(o => o.Customer!.Country).Select(g => new { g.Key, Count = g.Count(), Sum = g.Sum(o => o.Total) }).ToSql(),
            Across(s.Query<Order>()).GroupBy(o => o.Customer!.Country).Select(g => new { g.Key, Count = g.Count(), Sum = g.Sum(o => o.Total) }).ToSql());
        // A Where on the groups is the HAVING; the groups ordered before the projection.
        Assert.Equal(
            s.Query<Order>().Where(o => !o.IsDeleted).GroupBy(o => o.Status).Where(g => g.Count() > 2).OrderBy(g => g.Key).Select(g => new { g.Key, Max = g.Max(o => o.Total) }).ToSql(),
            Across(s.Query<Order>()).Where(o => !o.IsDeleted).GroupBy(o => o.Status).Where(g => g.Count() > 2).OrderBy(g => g.Key).Select(g => new { g.Key, Max = g.Max(o => o.Total) }).ToSql());
        Assert.Equal(
            s.Query<Order>().GroupBy(o => new { o.CustomerId, o.Status }).Select(g => new { g.Key.CustomerId, g.Key.Status, Large = g.Count(o => o.Total > 100m), Mean = g.Average(o => o.Total) }).ToSql(),
            Across(s.Query<Order>()).GroupBy(o => new { o.CustomerId, o.Status }).Select(g => new { g.Key.CustomerId, g.Key.Status, Large = g.Count(o => o.Total > 100m), Mean = g.Average(o => o.Total) }).ToSql());
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task A_group_reads_what_the_seed_holds(SqlDialect dialect)
    {
        if (Skip(dialect))
            return;
        var seed = databases.Seed;
        using var session = databases.Session(dialect);
        var orders = Across(session.Query<Order>());

        var expected = seed.Orders.GroupBy(o => o.Status).Where(g => g.Count() > 2).OrderBy(g => g.Key).Select(g => (g.Key, g.Count(), g.Max(o => o.Total))).ToList();
        var read = await orders.GroupBy(o => o.Status).Where(g => g.Count() > 2).OrderBy(g => g.Key).Select(g => new { g.Key, Count = g.Count(), Max = g.Max(o => o.Total) }).ToListAsync();
        Assert.Equal(expected, read.Select(x => (x.Key, x.Count, x.Max)));

        var byCountry = seed.Orders.GroupBy(o => seed.Customers.First(c => c.Id == o.CustomerId).Country).Select(g => (g.Key, g.Count(), g.Sum(o => o.Total))).OrderBy(x => x.Key).ToList();
        var countries = await orders.GroupBy(o => o.Customer!.Country).Select(g => new { g.Key, Count = g.Count(), Sum = g.Sum(o => o.Total) }).ToListAsync();
        Assert.Equal(byCountry, countries.Select(x => (x.Key, x.Count, x.Sum)).OrderBy(x => x.Key));
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public void A_set_operation_renders_as_the_compiled_chain(SqlDialect dialect)
    {
        var s = Session(dialect);
        Assert.Equal(
            s.Query<Order>().Where(o => o.Status == OrderStatus.Open).Union(s.Query<Order>().Where(o => o.Total > 100m)).ToSql(),
            Across(s.Query<Order>()).Where(o => o.Status == OrderStatus.Open).Union(Across(s.Query<Order>()).Where(o => o.Total > 100m)).ToSql());
        Assert.Equal(
            s.Query<Order>().Where(o => o.Status == OrderStatus.Open).Concat(s.Query<Order>().Where(o => o.Total > 100m)).OrderBy(o => o.Number).Skip(2).Take(5).ToSql(),
            Across(s.Query<Order>()).Where(o => o.Status == OrderStatus.Open).Concat(Across(s.Query<Order>()).Where(o => o.Total > 100m)).OrderBy(o => o.Number).Skip(2).Take(5).ToSql());
        Assert.Equal(
            s.Query<Order>().Except(s.Query<Order>().Where(o => o.IsDeleted)).Take(3).ToSql(),
            Across(s.Query<Order>()).Except(Across(s.Query<Order>()).Where(o => o.IsDeleted)).Take(3).ToSql());
        // The other chain held in a variable another layer built, and a third member: the first two nested as one.
        var large = Across(s.Query<Order>()).Where(o => o.Total > 100m);
        Assert.Equal(
            s.Query<Order>().Where(o => o.Status == OrderStatus.Open).Union(s.Query<Order>().Where(o => o.Total > 100m)).Intersect(s.Query<Order>().Where(o => !o.IsDeleted)).ToSql(),
            Across(s.Query<Order>()).Where(o => o.Status == OrderStatus.Open).Union(large).Intersect(Across(s.Query<Order>()).Where(o => !o.IsDeleted)).ToSql());
        Assert.Equal(
            s.Query<Order>().Union(s.Query<Order>()).Distinct().OrderByDescending(o => o.Total).ToSql(),
            Across(s.Query<Order>()).Union(Across(s.Query<Order>())).Distinct().OrderByDescending(o => o.Total).ToSql());
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task A_set_operation_reads_what_the_seed_holds(SqlDialect dialect)
    {
        if (Skip(dialect))
            return;
        var seed = databases.Seed;
        using var session = databases.Session(dialect);
        var open = Across(session.Query<Order>()).Where(o => o.Status == OrderStatus.Open);
        var large = Across(session.Query<Order>()).Where(o => o.Total > 100m);

        var union = seed.Orders.Where(o => o.Status == OrderStatus.Open).Union(seed.Orders.Where(o => o.Total > 100m)).Select(o => o.Id).Order().ToList();
        Assert.Equal(union, (await open.Union(large).ToListAsync()).Select(o => o.Id).Order());
        Assert.Equal(union.Count, await open.Union(large).CountAsync());

        var both = seed.Orders.Count(o => o.Status == OrderStatus.Open) + seed.Orders.Count(o => o.Total > 100m);
        Assert.Equal(both, await open.Concat(large).CountAsync());

        var page = seed.Orders.Where(o => o.Status == OrderStatus.Open).Except(seed.Orders.Where(o => o.Total > 100m)).OrderBy(o => o.Number).Skip(1).Take(3).Select(o => o.Id).ToList();
        Assert.Equal(page, (await open.Except(large).OrderBy(o => o.Number).Skip(1).Take(3).ToListAsync()).Select(o => o.Id));

        var intersect = seed.Orders.Where(o => o.Status == OrderStatus.Open).Intersect(seed.Orders.Where(o => o.Total > 100m)).Any();
        Assert.Equal(intersect, await open.Intersect(large).AnyAsync());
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
