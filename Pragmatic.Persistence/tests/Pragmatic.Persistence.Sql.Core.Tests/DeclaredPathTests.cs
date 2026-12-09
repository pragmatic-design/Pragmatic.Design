using Pragmatic.Persistence.Workload;
using Xunit;

namespace Pragmatic.Persistence.Sql.Core.Tests;

/// <summary>A line with its order's customer: a declared member two navigations away.</summary>
[MapFrom<OrderLine>]
public sealed class LineCustomerDto
{
    public string Sku { get; set; } = "";

    [MapProperty("Order.Customer.Name")]
    public string CustomerName { get; set; } = "";
}

/// <summary>
///     <c>[MapProperty("Order.Customer.Name")]</c>: one join per navigation, under the nested alias a lambda over the same path gets, and the column of
///     the last one. Compared with LINQ over the seed.
/// </summary>
[Collection("databases")]
public class DeclaredPathTests(TestDatabases databases)
{
    public static TheoryData<SqlDialect> Dialects => [SqlDialect.Sqlite, SqlDialect.PostgreSql, SqlDialect.SqlServer, SqlDialect.MySql, SqlDialect.Oracle];

    private static SqlSession Session(SqlDialect dialect) => new(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"), dialect);

    [Fact]
    public void A_path_through_two_navigations_joins_each()
    {
        Assert.Equal(
            "SELECT t.\"Sku\", j_Order_Customer.\"Name\" FROM \"OrderLines\" t INNER JOIN \"Orders\" j_Order ON j_Order.\"Id\" = t.\"OrderId\""
            + " INNER JOIN \"Customers\" j_Order_Customer ON j_Order_Customer.\"Id\" = j_Order.\"CustomerId\"",
            Session(SqlDialect.PostgreSql).Query<OrderLine>().Project<LineCustomerDto>().ToSql());
        // A filter on the same path reads the same joins: one each, not a second under the alias.
        Assert.Equal(
            "SELECT t.\"Sku\", j_Order_Customer.\"Name\" FROM \"OrderLines\" t INNER JOIN \"Orders\" j_Order ON j_Order.\"Id\" = t.\"OrderId\""
            + " INNER JOIN \"Customers\" j_Order_Customer ON j_Order_Customer.\"Id\" = j_Order.\"CustomerId\" WHERE (j_Order_Customer.\"Country\" = @p0)",
            Session(SqlDialect.PostgreSql).Query<OrderLine>().Where(l => l.Order!.Customer!.Country == "IT").Project<LineCustomerDto>().ToSql());
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public void A_path_at_runtime_renders_as_the_compiled_chain(SqlDialect dialect)
    {
        var s = Session(dialect);
        Assert.Equal(s.Query<OrderLine>().Project<LineCustomerDto>().ToSql(), Across(s.Query<OrderLine>()).Project<OrderLine, LineCustomerDto>().ToSql());
    }

    /// <summary>A queryable handed over by another layer: typed IQueryable, so the chain runs on the runtime path.</summary>
    private static IQueryable<T> Across<T>(IQueryable<T> source) => source;

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task A_path_through_two_navigations_reads_what_the_seed_holds(SqlDialect dialect)
    {
        if (dialect != SqlDialect.Sqlite && databases.DockerUnavailable is not null)
            return;
        var seed = databases.Seed;
        using var session = databases.Session(dialect);
        var orderId = seed.Orders[0].Id;
        var customer = seed.Customers.Single(c => c.Id == seed.Orders[0].CustomerId).Name;
        var expected = seed.Lines.Where(l => l.OrderId == orderId).Select(l => l.Sku).OrderBy(s => s, StringComparer.Ordinal).ToList();
        Assert.NotEmpty(expected);

        var read = await session.Query<OrderLine>().Where((l, id) => l.OrderId == id, orderId).OrderBy(l => l.Sku).Project<LineCustomerDto>().ToListAsync();
        Assert.Equal(expected, read.Select(r => r.Sku).ToList());
        Assert.All(read, r => Assert.Equal(customer, r.CustomerName));
    }
}
