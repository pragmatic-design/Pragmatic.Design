using Conformance.Sales.Entities;
using Conformance.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Conformance.Tests.Cases;

/// <summary>
///     A row that refers to another by its natural key: <c>[Relation.ManyToOne&lt;Currency&gt;(ToLogicKey = true)]</c>.
/// </summary>
/// <remarks>
///     <para>
///         The price list stores <c>"EUR"</c>, not the currency's Guid. Nothing in the application checks that the code
///         exists: the foreign key the migrator applied on <c>Currency.Code</c> does, and EF Core reads the navigation
///         through <c>HasPrincipalKey</c>.
///     </para>
///     <para>
///         ⚠️ The refusal is measured on the table, not on the status code: an application that refused every price list
///         would answer the same way, and <c>AKnownCode_IsWrittenAndNavigable</c> is its control.
///     </para>
/// </remarks>
public class TheNaturalKeyReference(PostgresFixture fixture) : E2ETestBase(fixture)
{
    private static string AFreshCode() => "C" + Guid.NewGuid().ToString("N")[..7];

    [Fact]
    public async Task ACodeNoCurrencyHas_IsRefusedByTheDatabase()
    {
        var name = "list-" + Guid.NewGuid().ToString("N")[..8];

        var response = await PostAsync("/api/price-lists", new { name, currencyCode = AFreshCode() });

        response.IsSuccessStatusCode.Should().BeFalse("no currency has that code, and the foreign key is on Currency.Code");

        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
        (await db.Set<PriceList>().AsNoTracking().AnyAsync(p => p.Name == name))
            .Should().BeFalse("the row the database refused is not there");
    }

    [Fact]
    public async Task AKnownCode_IsWrittenAndNavigable()
    {
        var code = AFreshCode();
        var name = "list-" + Guid.NewGuid().ToString("N")[..8];
        (await PostAsync("/api/currencies", new { code, name = "Euro" })).EnsureSuccessStatusCode();

        (await PostAsync("/api/price-lists", new { name, currencyCode = code })).EnsureSuccessStatusCode();

        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
        var list = await db.Set<PriceList>().AsNoTracking().Include(p => p.Currency).SingleAsync(p => p.Name == name);

        list.CurrencyCode.Should().Be(code, "the row holds the code, not the currency's id");
        list.Currency.Should().NotBeNull();
        list.Currency!.Name.Should().Be("Euro", "the navigation is joined on the code");
    }
}
