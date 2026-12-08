using Pragmatic.Persistence.Workload;
using Xunit;

namespace Pragmatic.Persistence.Sql.Core.Tests;

/// <summary>
///     A Where, an OrderBy or a GroupBy after an anonymous Select: the projection is the row from there on, as a join's result is, and each
///     member read later is the expression it was projected from, in the same statement.
/// </summary>
[Collection("databases")]
public class ReopenedProjectionTests(TestDatabases databases)
{
    public static TheoryData<SqlDialect> Dialects => [SqlDialect.Sqlite, SqlDialect.PostgreSql, SqlDialect.SqlServer, SqlDialect.MySql, SqlDialect.Oracle];

    private static SqlSession Session(SqlDialect dialect) => new(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"), dialect);

    [Fact]
    public void An_operator_after_a_select_reads_the_projected_expressions()
    {
        var s = Session(SqlDialect.PostgreSql);
        Assert.Equal(
            "SELECT t.\"Number\", t.\"Total\" FROM \"Orders\" t WHERE (t.\"Total\" > @p0)",
            s.Query<Order>().Select(o => new { o.Number, o.Total }).Where(x => x.Total > 1m).ToSql());
        Assert.Equal(
            "SELECT t.\"Number\", (SELECT COUNT(*) FROM \"OrderLines\" c1 WHERE c1.\"OrderId\" = t.\"Id\") FROM \"Orders\" t"
            + " ORDER BY (SELECT COUNT(*) FROM \"OrderLines\" c1 WHERE c1.\"OrderId\" = t.\"Id\") DESC, t.\"Number\" LIMIT @p0",
            s.Query<Order>().Select(o => new { o.Number, Lines = o.Lines.Count }).OrderByDescending(x => x.Lines).ThenBy(x => x.Number).Take(5).ToSql());
        Assert.Equal(
            "SELECT t.\"Status\", SUM(t.\"Total\") FROM \"Orders\" t GROUP BY t.\"Status\"",
            s.Query<Order>().Select(o => new { o.Status, o.Total }).GroupBy(x => x.Status).Select(g => new { g.Key, Sum = g.Sum(x => x.Total) }).ToSql());
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public void An_operator_after_a_select_at_runtime_renders_as_the_compiled_chain(SqlDialect dialect)
    {
        var s = Session(dialect);
        Assert.Equal(
            s.Query<Order>().Select(o => new { o.Number, o.Total }).Where(x => x.Total > 1m).OrderBy(x => x.Number).ToSql(),
            Across(s.Query<Order>()).Select(o => new { o.Number, o.Total }).Where(x => x.Total > 1m).OrderBy(x => x.Number).ToSql());
        Assert.Equal(
            s.Query<Order>().Select(o => new { o.Number, Lines = o.Lines.Count }).OrderByDescending(x => x.Lines).ThenBy(x => x.Number).Take(5).ToSql(),
            Across(s.Query<Order>()).Select(o => new { o.Number, Lines = o.Lines.Count }).OrderByDescending(x => x.Lines).ThenBy(x => x.Number).Take(5).ToSql());
        // A GroupBy after the projection would rebuild each aggregate's generic method over the entity: compile time only, and said so.
        var refused = Assert.Throws<NotSupportedException>(() => Across(s.Query<Order>()).Select(o => new { o.Status, o.Total }).GroupBy(x => x.Status).Select(g => new { g.Key, Sum = g.Sum(x => x.Total) }).ToSql());
        Assert.Contains("compile time only", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A queryable handed over by another layer: typed IQueryable, so the chain runs on the runtime path.</summary>
    private static IQueryable<T> Across<T>(IQueryable<T> source) => source;

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task An_operator_after_a_select_reads_what_the_seed_holds(SqlDialect dialect)
    {
        if (dialect != SqlDialect.Sqlite && databases.DockerUnavailable is not null)
            return;
        var seed = databases.Seed;
        using var session = databases.Session(dialect);

        var large = seed.Orders.Where(o => o.Total > 2000m).Select(o => o.Number).Order(StringComparer.Ordinal).ToList();
        Assert.NotEmpty(large);
        var read = await session.Query<Order>().Select(o => new { o.Number, o.Total }).Where(x => x.Total > 2000m).ToListAsync();
        Assert.Equal(large, read.Select(x => x.Number).Order(StringComparer.Ordinal));

        var top = seed.Orders.OrderByDescending(o => o.Total).ThenBy(o => o.Number, StringComparer.Ordinal).Take(5).Select(o => o.Number).ToList();
        Assert.Equal(top, (await session.Query<Order>().Select(o => new { o.Number, o.Total }).OrderByDescending(x => x.Total).ThenBy(x => x.Number).Take(5).ToListAsync()).Select(x => x.Number));

        var byStatus = seed.Orders.GroupBy(o => o.Status).Select(g => (g.Key, g.Count())).OrderBy(x => x.Key).ToList();
        var grouped = await session.Query<Order>().Select(o => new { o.Status, o.Number }).GroupBy(x => x.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        Assert.Equal(byStatus, grouped.Select(x => (x.Key, x.Count)).OrderBy(x => x.Key));
    }
}
