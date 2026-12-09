using Pragmatic.Persistence.Workload;
using Xunit;

namespace Pragmatic.Persistence.Sql.Core.Tests;

/// <summary>
///     A collection of the row reduced to one column in any projection (<c>o.Lines.Select(l => l.Sku).ToList()</c>): a correlated subquery that returns
///     the values as an array column holds them, a native array on PostgreSQL and a JSON array elsewhere; an order without lines reads an empty list.
/// </summary>
[Collection("databases")]
public class ProjectedListTests(TestDatabases databases)
{
    public static TheoryData<SqlDialect> Dialects => [SqlDialect.Sqlite, SqlDialect.PostgreSql, SqlDialect.SqlServer, SqlDialect.MySql, SqlDialect.Oracle];

    private static SqlSession Session(SqlDialect dialect) => new(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"), dialect);

    [Fact]
    public void A_nested_list_is_a_correlated_array()
    {
        Assert.Equal(
            "SELECT t.\"Number\", ARRAY(SELECT c1.\"Sku\" FROM \"OrderLines\" c1 WHERE c1.\"OrderId\" = t.\"Id\") FROM \"Orders\" t",
            Session(SqlDialect.PostgreSql).Query<Order>().Select(o => new { o.Number, Skus = o.Lines.Select(l => l.Sku).ToList() }).ToSql());
        Assert.Equal(
            "SELECT t.\"Number\", (SELECT json_group_array(c1.\"Sku\") FROM \"OrderLines\" c1 WHERE c1.\"OrderId\" = t.\"Id\") FROM \"Orders\" t",
            Session(SqlDialect.Sqlite).Query<Order>().Select(o => new { o.Number, Skus = o.Lines.Select(l => l.Sku).ToList() }).ToSql());
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public void A_nested_list_at_runtime_renders_as_the_compiled_chain(SqlDialect dialect)
    {
        var s = Session(dialect);
        Assert.Equal(
            s.Query<Order>().Select(o => new { o.Number, Skus = o.Lines.Select(l => l.Sku).ToList(), Ids = o.Lines.Select(l => l.Id).ToArray() }).ToSql(),
            Across(s.Query<Order>()).Select(o => new { o.Number, Skus = o.Lines.Select(l => l.Sku).ToList(), Ids = o.Lines.Select(l => l.Id).ToArray() }).ToSql());
    }

    /// <summary>A queryable handed over by another layer: typed IQueryable, so the chain runs on the runtime path.</summary>
    private static IQueryable<T> Across<T>(IQueryable<T> source) => source;

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task A_nested_list_reads_what_the_seed_holds(SqlDialect dialect)
    {
        if (dialect != SqlDialect.Sqlite && databases.DockerUnavailable is not null)
            return;
        var seed = databases.Seed;
        var customerId = seed.BusyCustomer.Id;
        using var session = databases.Session(dialect);
        using var transaction = session.BeginTransaction();
        var empty = new Order { Id = Guid.NewGuid(), CustomerId = customerId, Number = "LST-" + Guid.NewGuid().ToString("N")[..8], CreatedAt = DateTimeOffset.UtcNow };
        await session.InsertAsync(empty);

        var rows = await session.Query<Order>().Where((o, c) => o.CustomerId == c, customerId)
            .Select(o => new { o.Id, Skus = o.Lines.Select(l => l.Sku).ToList(), Quantities = o.Lines.Select(l => l.Quantity).ToArray(), Lines = o.Lines.Select(l => l.Id).ToList() })
            .ToListAsync();
        Assert.Equal(seed.Orders.Count(o => o.CustomerId == customerId) + 1, rows.Count);
        foreach (var row in rows)
        {
            var lines = seed.Lines.Where(l => l.OrderId == row.Id).ToList(); // none for the order inserted here
            Assert.Equal(lines.Select(l => l.Sku).Order(StringComparer.Ordinal), row.Skus.Order(StringComparer.Ordinal));
            Assert.Equal(lines.Select(l => l.Quantity).Order(), row.Quantities.Order());
            Assert.Equal(lines.Select(l => l.Id).Order(), row.Lines.Order());
        }

        Assert.Contains(rows, r => r.Id == empty.Id && r.Skus.Count == 0);
        Assert.Contains(rows, r => r.Skus.Count > 1);
        transaction.Rollback();
    }
}
