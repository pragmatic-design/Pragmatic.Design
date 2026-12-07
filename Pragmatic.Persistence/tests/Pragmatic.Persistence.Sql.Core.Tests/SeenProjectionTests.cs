using System.Linq.Expressions;
using Pragmatic.Persistence.Sql.Core.Tests.SeenProjections;
using Pragmatic.Persistence.Workload;
using Xunit;

namespace Pragmatic.Persistence.Sql.Core.Tests;

/// <summary>
///     A Select written on an <c>IQueryable&lt;T&gt;</c> of an entity, run by the runtime path: the generator saw the lambda where it is written and
///     registered its columns and reader for that lambda, so an anonymous type or a DTO without [MapFrom] is read without reflection. A lambda
///     built at runtime was seen by nobody, and is refused as before.
/// </summary>
[Collection("databases")]
public class SeenProjectionTests(TestDatabases databases)
{
    public static TheoryData<SqlDialect> Dialects => [SqlDialect.Sqlite, SqlDialect.PostgreSql, SqlDialect.SqlServer, SqlDialect.MySql, SqlDialect.Oracle];

    private bool Skip(SqlDialect dialect) => dialect != SqlDialect.Sqlite && databases.DockerUnavailable is not null;

    private static SqlSession Session(SqlDialect dialect) => new(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"), dialect);

    /// <summary>A queryable handed over by another layer: the call site of the Select cannot walk back to Query&lt;T&gt;().</summary>
    private static IQueryable<T> Across<T>(IQueryable<T> source) => source;

    [Theory]
    [MemberData(nameof(Dialects))]
    public void The_runtime_path_renders_a_seen_projection_as_the_compiled_chain(SqlDialect dialect)
    {
        var session = Session(dialect);
        var orders = Across<Order>(session.Query<Order>());
        Assert.Equal(
            session.Query<Order>().Select(o => new { o.Number, Customer = o.Customer!.Name }).ToSql(),
            orders.Select(o => new { o.Number, Customer = o.Customer!.Name }).ToSql());
        Assert.Equal(
            session.Query<Order>().Select(o => new PlainOrderDto { Number = o.Number, Total = o.Total }).ToSql(),
            orders.Select(o => new PlainOrderDto { Number = o.Number, Total = o.Total }).ToSql());
        Assert.Equal(
            session.Query<Order>().Select(o => new { o.Number, Gross = o.Total * 2m, Open = o.Status == OrderStatus.Open ? "open" : "closed" }).ToSql(),
            orders.Select(o => new { o.Number, Gross = o.Total * 2m, Open = o.Status == OrderStatus.Open ? "open" : "closed" }).ToSql());
        var lines = Across<OrderLine>(session.Query<OrderLine>());
        Assert.Equal(
            session.Query<OrderLine>().Select(l => new { l.Sku, l.Order!.Number, l.Order.Customer!.Name }).ToSql(),
            lines.Select(l => new { l.Sku, l.Order!.Number, l.Order.Customer!.Name }).ToSql());
        Assert.Equal(
            session.Query<Order>().Select(o => new { o.Number, Lines = o.Lines.Count }).ToSql(),
            orders.Select(o => new { o.Number, Lines = o.Lines.Count }).ToSql());
    }

    [Fact]
    public void A_select_built_at_runtime_is_still_refused()
    {
        var row = Expression.Parameter(typeof(Order), "o");
        var dto = Expression.MemberInit(
            Expression.New(typeof(PlainOrderDto)),
            Expression.Bind(typeof(PlainOrderDto).GetProperty(nameof(PlainOrderDto.Number))!, Expression.Property(row, nameof(Order.Number))));
        var selector = Expression.Lambda<Func<Order, PlainOrderDto>>(dto, row);
        var orders = Across<Order>(Session(SqlDialect.PostgreSql).Query<Order>());
        var refused = Assert.Throws<NotSupportedException>(() => orders.Select(selector).ToSql());
        Assert.StartsWith("A runtime projection into PlainOrderDto needs it declared", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_second_join_of_a_seen_projection_carries_its_targets_rules()
    {
        var session = Session(SqlDialect.PostgreSql);
        var visits = Across<SeenVisit>(session.Query<SeenVisit>());
        var runtime = visits.Select(v => new { v.Note, Region = v.Site!.Region!.Name }).ToSql();
        Assert.Equal(session.Query<SeenVisit>().Select(v => new { v.Note, Region = v.Site!.Region!.Name }).ToSql(), runtime);
        Assert.Contains("j_Site_Region.\"IsClosed\"", runtime, StringComparison.Ordinal);
    }

    [Fact]
    public void A_select_inside_an_expression_tree_stays_system_linqs()
    {
        // A node of a tree, not a call: intercepting it would put the generated method where every provider reading the tree expects Queryable.Select.
        var orders = Across<Order>(Session(SqlDialect.PostgreSql).Query<Order>());
        Expression<Func<Customer, bool>> predicate = c => orders.Select(o => o.CustomerId).Contains(c.Id);
        var contains = (MethodCallExpression)predicate.Body;
        var select = (MethodCallExpression)contains.Arguments[0];
        Assert.Equal(typeof(Queryable), select.Method.DeclaringType);
    }

    [Fact]
    public void Two_seen_lambdas_into_one_type_are_two_shapes()
    {
        // The runtime path caches a plan by the tree's shape: two Selects into the same DTO read different columns, so they must not share one.
        var orders = Across<Order>(Session(SqlDialect.PostgreSql).Query<Order>());
        var own = orders.Select(o => new PlainOrderDto { Number = o.Number, Total = o.Total }).ToSql();
        var joined = orders.Select(o => new PlainOrderDto { Number = o.Customer!.Name, Total = o.Total }).ToSql();
        Assert.DoesNotContain("JOIN", own, StringComparison.Ordinal);
        Assert.Contains("j_Customer.\"Name\"", joined, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task A_seen_projection_reads_the_rows_of_the_compiled_chain(SqlDialect dialect)
    {
        if (Skip(dialect))
            return;
        var customerId = databases.Seed.BusyCustomer.Id;
        using var session = databases.Session(dialect);

        var compiled = await session.Query<Order>().Where((o, c) => o.CustomerId == c, customerId).OrderBy(o => o.Number).Take(10)
            .Select(o => new { o.Number, Customer = o.Customer!.Name, Gross = o.Total * 2m, Open = o.Status == OrderStatus.Open ? "open" : "closed" }).ToListAsync();
        var runtime = await Across<Order>(session.Query<Order>()).Where(o => o.CustomerId == customerId).OrderBy(o => o.Number).Take(10)
            .Select(o => new { o.Number, Customer = o.Customer!.Name, Gross = o.Total * 2m, Open = o.Status == OrderStatus.Open ? "open" : "closed" }).ToListAsync();
        Assert.Equal(10, runtime.Count);
        Assert.Equal(compiled, runtime);

        var plainCompiled = await session.Query<Order>().Where((o, c) => o.CustomerId == c, customerId).OrderBy(o => o.Number).Take(10)
            .Select(o => new PlainOrderDto { Number = o.Number, Total = o.Total }).ToListAsync();
        var plainRuntime = await Across<Order>(session.Query<Order>()).Where(o => o.CustomerId == customerId).OrderBy(o => o.Number).Take(10)
            .Select(o => new PlainOrderDto { Number = o.Number, Total = o.Total }).ToListAsync();
        Assert.Equal(plainCompiled.Select(d => (d.Number, d.Total)), plainRuntime.Select(d => (d.Number, d.Total)));

        var orderId = databases.Seed.Orders[4321].Id;
        var linesCompiled = await session.Query<OrderLine>().Where((l, id) => l.OrderId == id, orderId).OrderBy(l => l.Sku)
            .Select(l => new { l.Sku, l.Order!.Number, l.Order.Customer!.Name }).ToListAsync();
        var linesRuntime = await Across<OrderLine>(session.Query<OrderLine>()).Where(l => l.OrderId == orderId).OrderBy(l => l.Sku)
            .Select(l => new { l.Sku, l.Order!.Number, l.Order.Customer!.Name }).ToListAsync();
        Assert.NotEmpty(linesRuntime);
        Assert.Equal(linesCompiled, linesRuntime);
    }
}
