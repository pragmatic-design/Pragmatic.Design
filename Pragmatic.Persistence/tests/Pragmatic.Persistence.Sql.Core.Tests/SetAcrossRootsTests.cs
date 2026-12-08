using Pragmatic.Persistence.Workload;
using Xunit;

namespace Pragmatic.Persistence.Sql.Core.Tests;

/// <summary>
///     A set operation whose two chains start at different entities: each member reads its own table, with its own rules, and both project the
///     same members, which is what the result's reader reads. The text columns share a collation: SQL Server refuses a UNION of two that do not.
/// </summary>
[Collection("databases")]
public class SetAcrossRootsTests(TestDatabases databases)
{
    public static TheoryData<SqlDialect> Dialects => [SqlDialect.Sqlite, SqlDialect.PostgreSql, SqlDialect.SqlServer, SqlDialect.MySql, SqlDialect.Oracle];

    private static SqlSession Session(SqlDialect dialect) => new(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"), dialect);

    [Fact]
    public void A_union_of_two_entities_selects_from_each_table()
    {
        var s = Session(SqlDialect.PostgreSql);
        Assert.Equal(
            "SELECT t.\"Email\" AS c0 FROM \"Customers\" t UNION SELECT t.\"Sku\" AS c0 FROM \"OrderLines\" t",
            s.Query<Customer>().Select(c => c.Email).Union(s.Query<OrderLine>().Select(l => l.Sku)).ToSql());
    }

    [Fact]
    public void A_union_of_two_entities_at_runtime_names_what_it_needs()
    {
        // The runtime path's members read their entity's rows, unprojected: two entities' rows have no shape in common, so it refuses and says where to write it.
        var s = Session(SqlDialect.PostgreSql);
        IQueryable<Customer> composed = s.Query<Customer>();
        var refused = Assert.Throws<NotSupportedException>(() => composed.Select(c => c.Email).Union(s.Query<OrderLine>().Select(l => l.Sku)).ToSql());
        Assert.Contains("reads the entity's rows", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task A_union_of_two_entities_reads_both_tables(SqlDialect dialect)
    {
        if (dialect != SqlDialect.Sqlite && databases.DockerUnavailable is not null)
            return;
        var seed = databases.Seed;
        var order = seed.Orders[0];
        using var session = databases.Session(dialect);
        var expected = seed.Customers.Where(c => c.Id == order.CustomerId).Select(c => c.Email)
            .Union(seed.Lines.Where(l => l.OrderId == order.Id).Select(l => l.Sku)).Order(StringComparer.Ordinal).ToList();
        Assert.True(expected.Count > 1);

        var read = await session.Query<Customer>().Where((c, id) => c.Id == id, order.CustomerId).Select(c => c.Email)
            .Union(session.Query<OrderLine>().Where((l, id) => l.OrderId == id, order.Id).Select(l => l.Sku)).ToListAsync();
        Assert.Equal(expected, read.Order(StringComparer.Ordinal));
    }
}
