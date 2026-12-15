using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Pragmatic.Identity;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Documents;
using Pragmatic.Persistence.Documents.Mongo.Bson;
using Pragmatic.Persistence.Query.Filters;
using Pragmatic.Persistence.Repository;
using Pragmatic.Persistence.Sql;
using PragmaticEntities.Tests;
using PragmaticNaming.Tests.Entities;
using Xunit;

namespace PragmaticNaming.Tests;

/// <summary>
///     One host under <c>PragmaticNamingConvention</c> = <c>SnakeCase</c>, a boundary on each engine: each writes a row through Pragmatic's
///     contracts and reads it back, and the row is then read from the database by the snake_case names, as a hand-written query, a report or a
///     view reads it. The schema those names are checked against is the one the migrator created from the generated description.
/// </summary>
public sealed class SnakeCaseOnThreeEnginesTests(NamingConventionDatabases databases) : IClassFixture<NamingConventionDatabases>
{
    private const string Reviews = "reviews";

    [Fact]
    public async Task EfCore_writes_and_reads_an_order_line_by_its_snake_case_columns()
    {
        var code = Code();
        var customer = new Customer { DisplayName = "Anna" };
        var line = new OrderLine { ProductCode = code, Sku = "SKU-1", Quantity = 3 };
        line.SetCustomerId(customer.Id);
        await using (var sales = Sales())
        {
            sales.Customers.Add(customer);
            sales.OrderLines.Add(line);
            await sales.SaveChangesAsync();
        }

        await using (var sales = Sales())
        {
            var found = await sales.OrderLines.SingleAsync(l => l.ProductCode == code);
            Assert.Equal((customer.Id, "SKU-1", 3), (found.CustomerId, found.Sku, found.Quantity));
        }

        var row = await RowAsync("""SELECT customer_id, "SKU", quantity, is_deleted FROM order_lines WHERE product_code = @code""", code);
        Assert.Equal([customer.Id, "SKU-1", 3, false], row);
    }

    [Fact]
    public async Task The_Sql_engine_writes_and_reads_a_stock_line_by_its_snake_case_columns()
    {
        var code = Code();
        var shelf = new Shelf { ShelfCode = "A1" };
        var line = new StockLine { ProductCode = code, Sku = "SKU-2", OnHand = 7 };
        line.SetShelfId(shelf.Id);
        await using var provider = Host();
        await using (var scope = provider.CreateAsyncScope())
        {
            var warehouse = scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(typeof(WarehouseBoundary));
            scope.ServiceProvider.GetRequiredService<IRepository<Shelf>>().Add(shelf);
            await warehouse.SaveChangesAsync();
            scope.ServiceProvider.GetRequiredService<IRepository<StockLine>>().Add(line);
            await warehouse.SaveChangesAsync();
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var found = Assert.Single(await scope.ServiceProvider.GetRequiredService<IRepository<StockLine>>().FindAsync(Specs.StockOf(code)));
            Assert.Equal((shelf.Id, "SKU-2", 7), (found.ShelfId, found.Sku, found.OnHand));
        }

        var row = await RowAsync("""SELECT shelf_id, "SKU", on_hand, is_deleted FROM stock_lines WHERE product_code = @code""", code);
        Assert.Equal([shelf.Id, "SKU-2", 7, false], row);
    }

    [Fact]
    public async Task The_documents_engine_writes_and_reads_a_review_by_its_snake_case_fields()
    {
        var code = Code();
        var customer = Guid.NewGuid();
        var review = new ReviewLine { ProductCode = code, Sku = "SKU-3", Stars = 4 };
        review.SetCustomerId(customer);
        await using var provider = Host();
        await using (var scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IRepository<ReviewLine>>().Add(review);
            await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(typeof(ReviewsBoundary)).SaveChangesAsync();
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var found = Assert.Single(await scope.ServiceProvider.GetRequiredService<IRepository<ReviewLine>>().FindAsync(Specs.ReviewsOf(code)));
            Assert.Equal((customer, "SKU-3", 4), (found.CustomerId, found.Sku, found.Stars));
        }

        var fields = await FieldsAsync("review_lines", "product_code", code);
        Assert.Superset(new HashSet<string> { "_id", "customer_id", "product_code", "Sku", "stars", "is_deleted" }, fields);
        Assert.DoesNotContain("ProductCode", fields);
        Assert.DoesNotContain("CustomerId", fields);
    }

    /// <summary>A product code of its own per test: the three share the databases.</summary>
    private static string Code() => "P-" + Guid.NewGuid().ToString("N")[..10];

    private SalesDbContext Sales() => new(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(databases.PostgreSql).Options);

    private ServiceProvider Host()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentUser>(new TestUser("anna"));
        services.AddSingleton<ITenantContext>(new TenantScope());
        services.AddScoped<IQueryFilterToggle, QueryFilterToggle>();
        services.AddWarehouseBoundaryPersistence((_, filters) => new SqlSession(Open(databases.PostgreSql), SqlDialect.PostgreSql) { Filters = filters });
        services.AddReviewsBoundaryPersistence((_, filters) => new DocSession(databases.Mongo, Reviews) { Filters = filters });
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static NpgsqlConnection Open(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString);
        connection.Open();
        return connection;
    }

    /// <summary>The one row <paramref name="sql" /> selects for the product <paramref name="code" />, by the names the database has.</summary>
    private async Task<object?[]> RowAsync(string sql, string code)
    {
        await using var connection = new NpgsqlConnection(databases.PostgreSql);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("code", code);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), $"no row of {code} by those names");
        var values = new object?[reader.FieldCount];
        reader.GetValues(values!);
        Assert.False(await reader.ReadAsync(), $"more than one row of {code}");
        return values;
    }

    /// <summary>The field names of the one document of <paramref name="collection" /> whose <paramref name="field" /> is <paramref name="value" />.</summary>
    private async Task<HashSet<string>> FieldsAsync(string collection, string field, string value)
    {
        var reply = await databases.Mongo.RunCommandAsync(Reviews, w =>
        {
            w.Write("find", collection);
            w.StartDocument("filter");
            w.Write(field, value);
            w.EndDocument();
        });
        await using var cursor = databases.Mongo.Cursor(Reviews, reply);
        var documents = new List<HashSet<string>>();
        await foreach (var document in cursor)
            documents.Add(Names(document));
        return Assert.Single(documents);
    }

    private static HashSet<string> Names(BsonDocument document)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var reader = document.Reader();
        while (reader.ReadElement(out _, out var name))
        {
            names.Add(Encoding.UTF8.GetString(name));
            reader.Skip();
        }

        return names;
    }
}
