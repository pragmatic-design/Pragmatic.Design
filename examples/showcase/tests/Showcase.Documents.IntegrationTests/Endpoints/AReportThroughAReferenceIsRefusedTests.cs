using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Endpoints;

/// <summary>
///     The documents engine's side of ReportQueriesTests.AGroupThroughAReference_ReadsTheCallersRowsOnly, which this suite leaves out (#1145): a
///     document keeps a reference as its key, so a report grouped through <c>Property.Country</c> is refused when it is saved, naming why,
///     rather than accepted and failing on every run.
/// </summary>
public class AReportThroughAReferenceIsRefusedTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task AQueryGroupedThroughAReference_IsRefusedWhenSaved()
    {
        var client = CreateClientAs($"rq-doc-{Guid.NewGuid():N}", tenantId: $"rq-{Guid.NewGuid():N}"[..20]);
        var definition = new
        {
            source = "RoomType",
            groupBy = new[] { new { field = "PropertyCountry" } },
            aggregates = new[] { new { function = "sum", field = "TotalRooms", alias = "rooms" } },
        };

        var refused = await client.PostAsJsonAsync("/api/catalog/reports", new { name = "Rooms by country", definition }, JsonOptions);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest, await refused.Content.ReadAsStringAsync());
        (await refused.Content.ReadAsStringAsync()).Should().Contain("Property.Country");

        // The control: the same entity's own member is saved.
        var own = new
        {
            source = "RoomType",
            aggregates = new[] { new { function = "sum", field = "TotalRooms", alias = "rooms" } },
        };
        var saved = await client.PostAsJsonAsync("/api/catalog/reports", new { name = "Rooms", definition = own }, JsonOptions);
        saved.StatusCode.Should().Be(HttpStatusCode.Created, await saved.Content.ReadAsStringAsync());
        (await saved.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("id").GetGuid().Should().NotBe(Guid.Empty);
    }
}
