using System.Net;
using System.Text.Json;
using Conformance.Sales.Entities;
using Conformance.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Conformance.Tests.Cases;

/// <summary>
///     A frozen aggregate refuses the write that reaches it through its parent's operation: an order's lines, rewritten by
///     <c>PUT /api/orders/{id}/lines</c>, on PostgreSQL over HTTP (#1139).
/// </summary>
/// <remarks>
///     <para>
///         Demonstrates: the freeze is judged on the rows the save writes, not on the operation that wrote them. The order's
///         own row does not change when its lines do; what is refused is each <c>OrderLine</c>, because it is
///         <c>[PartOf&lt;Order&gt;]</c> and its order is frozen.
///     </para>
///     <para>
///         The order is frozen through its context, the way any write would: freezing is always allowed, and Conformance
///         has no <c>[Resource]</c> to scaffold the freeze operation on.
///     </para>
/// </remarks>
public class TheFrozenAggregate(PostgresFixture fixture) : E2ETestBase(fixture)
{
    [Fact]
    public async Task TheLinesOfAFrozenOrder_AreRefused_AndStayAsTheyWere()
    {
        var orderId = await AnOrderAsync();
        await FreezeAsync(orderId);

        var response = await PutAsync($"/api/orders/{orderId}/lines", new[]
        {
            new { id = Guid.Empty, product = "eggs", quantity = 3 },
        });

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.Conflict, body);
        using var problem = JsonDocument.Parse(body);
        problem.RootElement.GetProperty("code").GetString().Should().Be("RECORD_FROZEN");
        (await LinesAsync(orderId)).Should().BeEquivalentTo(["bread"], "the refused save wrote nothing");
    }

    /// <summary>The control: the same rewrite on an order that is not frozen goes through.</summary>
    [Fact]
    public async Task TheLinesOfAnOrderNotFrozen_AreRewritten()
    {
        var orderId = await AnOrderAsync();

        var response = await PutAsync($"/api/orders/{orderId}/lines", new[]
        {
            new { id = Guid.Empty, product = "eggs", quantity = 3 },
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await LinesAsync(orderId)).Should().BeEquivalentTo(["eggs"]);
    }

    private async Task<Guid> AnOrderAsync()
    {
        var created = await ReadAsync(await PostAsync("/api/orders", new
        {
            reference = $"FRZ-{Guid.NewGuid():N}"[..12],
            lines = new[] { new { product = "bread", quantity = 1 } },
        }));
        return created.GetProperty("id").GetGuid();
    }

    private async Task FreezeAsync(Guid orderId)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
        var order = await db.Set<Order>().SingleAsync(o => o.PersistenceId == orderId);
        order.IsFrozen = true;
        await db.SaveChangesAsync();
    }

    private async Task<List<string>> LinesAsync(Guid orderId)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SalesDbContext>().Set<OrderLine>()
            .Where(l => l.OrderId == orderId)
            .Select(l => l.Product)
            .ToListAsync();
    }
}
