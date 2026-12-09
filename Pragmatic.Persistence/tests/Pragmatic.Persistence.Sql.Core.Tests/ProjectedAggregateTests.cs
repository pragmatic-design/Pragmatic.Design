using Pragmatic.Persistence.Workload;
using Xunit;

namespace Pragmatic.Persistence.Sql.Core.Tests;

/// <summary>
///     An aggregate with a selector over a collection of the row, written in any projection rather than declared on a DTO: a correlated
///     subquery over the child's table. A Sum of no rows is zero, as in .NET; a Min, Max or Average of no rows is NULL, so it fills a nullable.
/// </summary>
[Collection("databases")]
public class ProjectedAggregateTests(TestDatabases databases)
{
    public static TheoryData<SqlDialect> Dialects => [SqlDialect.Sqlite, SqlDialect.PostgreSql, SqlDialect.SqlServer, SqlDialect.MySql, SqlDialect.Oracle];

    private static SqlSession Session(SqlDialect dialect) => new(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"), dialect);

    [Fact]
    public void An_aggregate_with_a_selector_is_a_correlated_subquery()
    {
        var s = Session(SqlDialect.PostgreSql);
        Assert.Equal(
            "SELECT t.\"Number\", (SELECT COALESCE(SUM(c1.\"Quantity\" * c1.\"UnitPrice\"), 0) FROM \"OrderLines\" c1 WHERE c1.\"OrderId\" = t.\"Id\"),"
            + " (SELECT MAX(c1.\"Quantity\") FROM \"OrderLines\" c1 WHERE c1.\"OrderId\" = t.\"Id\") FROM \"Orders\" t",
            s.Query<Order>().Select(o => new { o.Number, Sum = o.Lines.Sum(l => l.Quantity * l.UnitPrice), Most = o.Lines.Max(l => (int?)l.Quantity) }).ToSql());
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public void An_aggregate_at_runtime_renders_as_the_compiled_chain(SqlDialect dialect)
    {
        var s = Session(dialect);
        Assert.Equal(
            s.Query<Order>().Select(o => new { o.Number, Sum = o.Lines.Sum(l => l.Quantity * l.UnitPrice), Mean = o.Lines.Average(l => (double?)l.Quantity) }).ToSql(),
            Across(s.Query<Order>()).Select(o => new { o.Number, Sum = o.Lines.Sum(l => l.Quantity * l.UnitPrice), Mean = o.Lines.Average(l => (double?)l.Quantity) }).ToSql());
        // In a predicate too: the same correlated subquery.
        Assert.Equal(
            s.Query<Order>().Where(o => o.Lines.Sum(l => l.Quantity) > 10).ToSql(),
            Across(s.Query<Order>()).Where(o => o.Lines.Sum(l => l.Quantity) > 10).ToSql());
    }

    /// <summary>A queryable handed over by another layer: typed IQueryable, so the chain runs on the runtime path.</summary>
    private static IQueryable<T> Across<T>(IQueryable<T> source) => source;

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task An_aggregate_with_a_selector_reads_what_the_seed_holds(SqlDialect dialect)
    {
        if (dialect != SqlDialect.Sqlite && databases.DockerUnavailable is not null)
            return;
        var seed = databases.Seed;
        using var session = databases.Session(dialect);
        var before = new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero);
        var expected = seed.Orders.Where(o => o.CreatedAt < before)
            .Select(o => (o.Number, Sum: seed.Lines.Where(l => l.OrderId == o.Id).Sum(l => l.Quantity * l.UnitPrice), Least: (int?)seed.Lines.Where(l => l.OrderId == o.Id).Min(l => l.Quantity),
                Mean: (double?)seed.Lines.Where(l => l.OrderId == o.Id).Average(l => l.Quantity)))
            .OrderBy(x => x.Number, StringComparer.Ordinal).ToList();
        Assert.NotEmpty(expected);

        var read = await session.Query<Order>().Where((o, b) => o.CreatedAt < b, before).OrderBy(o => o.Number)
            .Select(o => new { o.Number, Sum = o.Lines.Sum(l => l.Quantity * l.UnitPrice), Least = o.Lines.Min(l => (int?)l.Quantity), Mean = o.Lines.Average(l => (double?)l.Quantity) })
            .ToListAsync();
        Assert.Equal(expected.Select(x => (x.Number, x.Sum, x.Least)), read.Select(x => (x.Number, x.Sum, x.Least)));
        Assert.All(expected.Zip(read), p => Assert.Equal(p.First.Mean!.Value, p.Second.Mean!.Value, 6));
    }
}
