using System.Net;
using System.Net.Http.Json;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Configuration;
using Pragmatic.Persistence.ReportQueries;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Endpoints;

/// <summary>
///     The catalogue's report queries (#1145), <c>[EnableReportQueries]</c> on <c>CatalogBoundary</c> and <c>[Reportable]</c> members of
///     <c>Property</c>: a query written as data at <c>/api/catalog/reports</c>, checked when it is saved, published, and run over the rows of the
///     caller's tenant.
/// </summary>
/// <remarks>
///     Each test works in tenants of its own, so the properties other tests create never reach its groups, and every count is exact. Nothing is
///     written past the routes, so the same tests run on the Sql and documents engines (the suite is linked there): a month's sum is checked
///     against the instants the routes report the properties were registered at.
/// </remarks>
public class ReportQueriesTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private const string Reports = "/api/catalog/reports";

    [Fact]
    public async Task AGroupedCountAndAMonthlySum_ArePublishedAndRead_AndAnotherTenantSeesOnlyItsOwnRows()
    {
        var (tenantA, tenantB) = (Tenant(), Tenant());
        var a = CreateClientAs($"rq-a-{Guid.NewGuid():N}", tenantId: tenantA);
        var b = CreateClientAs($"rq-b-{Guid.NewGuid():N}", tenantId: tenantB);
        var registered = new List<(DateTimeOffset At, int Stars)>
        {
            (await AddPropertyAsync(a, "IT", "Rimini", 3), 3),
            (await AddPropertyAsync(a, "IT", "Riccione", 4), 4),
            (await AddPropertyAsync(a, "FR", "Nice", 5), 5),
        };
        await AddPropertyAsync(b, "IT", "Cattolica", 2);

        var byCountry = await PublishAsync(a, "Properties by country", CountByCountry);
        var counted = await RunAsync(a, byCountry);
        Columns(counted).Should().Equal("Country:text", "properties:integer");
        Rows(counted).Should().Equal("FR|1", "IT|2");

        var byMonth = await PublishAsync(a, "Stars by month", new
        {
            source = "Property",
            groupBy = new[] { new { field = "CreatedAt", bucket = "month" } },
            aggregates = new[] { new { function = "sum", field = "StarRating", alias = "stars" } },
            orderBy = new[] { new { column = "CreatedAt_month" } },
        });
        var summed = await RunAsync(a, byMonth);
        Columns(summed).Should().Equal("CreatedAt_month:integer", "stars:integer");
        Rows(summed).Should().Equal(registered
            .GroupBy(p => (p.At.UtcDateTime.Year * 100) + p.At.UtcDateTime.Month)
            .OrderBy(g => g.Key)
            .Select(g => $"{g.Key.ToString(CultureInfo.InvariantCulture)}|{g.Sum(p => p.Stars).ToString(CultureInfo.InvariantCulture)}"));

        // The other tenant neither sees the first tenant's queries nor, running the same query, its rows.
        (await b.GetAsync($"{Reports}/{byCountry}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var theirs = await PublishAsync(b, "Properties by country", CountByCountry);
        Rows(await RunAsync(b, theirs)).Should().Equal("IT|1");
    }

    [Fact]
    public async Task AQueryNamingAMemberThatIsNotReportable_IsRefusedWhenSaved()
    {
        var client = CreateClientAs($"rq-{Guid.NewGuid():N}", tenantId: Tenant());

        var response = await client.PostAsJsonAsync(Reports, new
        {
            name = "By name",
            definition = new { source = "Property", groupBy = new[] { new { field = "Name" } }, aggregates = Count },
        }, JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("'Name' is not a reportable member of Property");
    }

    [Fact]
    public async Task AQueryNamingAMemberTheCallerMayNotRead_IsRefusedWhenSaved_AndSavedForOneWhoMay()
    {
        var tenant = Tenant();
        var definition = new { source = "Property", groupBy = new[] { new { field = "Segment" } }, aggregates = Count };
        var without = CreateClientAs($"rq-{Guid.NewGuid():N}", tenantId: tenant);

        var refused = await without.PostAsJsonAsync(Reports, new { name = "By segment", definition }, JsonOptions);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("you may not read 'Segment'");

        var with = CreateClientAs($"rq-{Guid.NewGuid():N}", tenantId: tenant);
        with.DefaultRequestHeaders.Remove("X-User-Permissions");
        with.DefaultRequestHeaders.Add("X-User-Permissions", "catalog.*,reports.property-segment.read");
        var saved = await with.PostAsJsonAsync(Reports, new { name = "By segment", definition }, JsonOptions);
        saved.StatusCode.Should().Be(HttpStatusCode.Created, await saved.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ARunOverTheTenantsRowLimit_ReturnsAnErrorNamingTheLimit()
    {
        var tenant = Tenant();
        var client = CreateClientAs($"rq-{Guid.NewGuid():N}", tenantId: tenant);
        foreach (var city in new[] { "Rimini", "Riccione", "Cattolica" })
            await AddPropertyAsync(client, "IT", city, 3);
        await Services.GetRequiredService<IConfigurationStore>().SetAsync(ReportQueryLimits.MaxRowsKey, "2", tenant);

        var byCity = new { source = "Property", groupBy = new[] { new { field = "City" } }, aggregates = Count };
        var refused = await client.GetAsync($"{Reports}/{await PublishAsync(client, "By city", byCity)}/run");
        refused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, await refused.Content.ReadAsStringAsync());
        (await refused.Content.ReadAsStringAsync()).Should().Contain("the limit of 2 rows (ReportQueries:MaxRows)");

        // The control: the same grouping asking for two rows itself answers them, cut by its own limit, not refused.
        var limited = await PublishAsync(client, "By city, two", new
        {
            source = "Property", groupBy = new[] { new { field = "City" } }, aggregates = Count,
            orderBy = new[] { new { column = "City" } }, limit = 2,
        });
        Rows(await RunAsync(client, limited)).Should().Equal("Cattolica|1", "Riccione|1");
    }

    /// <summary>
    ///     A member one reference away (<c>Property.Country</c> on a room type) groups through a join, and the join keeps the property's tenancy:
    ///     each tenant's sum holds its own room types only.
    /// </summary>
    [Fact]
    public async Task AGroupThroughAReference_ReadsTheCallersRowsOnly()
    {
        var (tenantA, tenantB) = (Tenant(), Tenant());
        var a = CreateClientAs($"rq-a-{Guid.NewGuid():N}", tenantId: tenantA);
        var b = CreateClientAs($"rq-b-{Guid.NewGuid():N}", tenantId: tenantB);
        var rimini = await AddPropertyIdAsync(a, "IT", "Rimini");
        var nice = await AddPropertyIdAsync(a, "FR", "Nice");
        await AddRoomTypeAsync(a, rimini, 5);
        await AddRoomTypeAsync(a, rimini, 2);
        await AddRoomTypeAsync(a, nice, 3);
        await AddRoomTypeAsync(b, await AddPropertyIdAsync(b, "IT", "Cattolica"), 40);

        var definition = new
        {
            source = "RoomType",
            groupBy = new[] { new { field = "PropertyCountry" } },
            aggregates = new[] { new { function = "sum", field = "TotalRooms", alias = "rooms" } },
            orderBy = new[] { new { column = "PropertyCountry" } },
        };
        var ofA = await RunAsync(a, await PublishAsync(a, "Rooms by country", definition));
        Columns(ofA).Should().Equal("PropertyCountry:text", "rooms:integer");
        Rows(ofA).Should().Equal("FR|3", "IT|7");

        Rows(await RunAsync(b, await PublishAsync(b, "Rooms by country", definition))).Should().Equal("IT|40");
    }

    private static readonly object[] Count = [new { function = "count", alias = "properties" }];

    private static readonly object CountByCountry = new
    {
        source = "Property",
        groupBy = new[] { new { field = "Country" } },
        aggregates = Count,
        orderBy = new[] { new { column = "Country" } },
    };

    private static string Tenant() => $"rq-{Guid.NewGuid():N}"[..20];

    private static async Task<Guid> PublishAsync(HttpClient client, string name, object definition)
    {
        var saved = await client.PostAsJsonAsync(Reports, new { name, definition }, JsonOptions);
        saved.StatusCode.Should().Be(HttpStatusCode.Created, await saved.Content.ReadAsStringAsync());
        var id = (await saved.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("id").GetGuid();

        var published = await client.PostAsync($"{Reports}/{id}/publish", null);
        published.StatusCode.Should().Be(HttpStatusCode.OK, await published.Content.ReadAsStringAsync());
        return id;
    }

    private static async Task<JsonElement> RunAsync(HttpClient client, Guid id)
    {
        var response = await client.GetAsync($"{Reports}/{id}/run");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
    }

    private static List<string> Columns(JsonElement result)
        => [.. result.GetProperty("columns").EnumerateArray().Select(c => $"{c.GetProperty("name").GetString()}:{c.GetProperty("type").GetString()}")];

    private static List<string> Rows(JsonElement result)
        => [.. result.GetProperty("rows").EnumerateArray().Select(r => string.Join("|", r.EnumerateArray().Select(v => v.ToString())))];

    /// <summary>A property of the client's tenant, and its id.</summary>
    private static async Task<Guid> AddPropertyIdAsync(HttpClient client, string country, string city, int stars = 3)
    {
        var code = $"RQ{Guid.NewGuid():N}"[..12];
        var response = await client.PostAsJsonAsync("/api/properties", new { code, name = $"{city} stay", city, country, starRating = stars }, JsonOptions);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("id").GetGuid();
    }

    private static async Task AddRoomTypeAsync(HttpClient client, Guid propertyId, int totalRooms)
    {
        var code = $"R{Guid.NewGuid():N}"[..8];
        var response = await client.PostAsJsonAsync("/api/room-types", new { propertyId, name = $"Room {code}", code, baseRate = 100m, totalRooms }, JsonOptions);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    /// <summary>A property of the client's tenant, and the instant the audit stamped it with, as its detail reports it.</summary>
    private static async Task<DateTimeOffset> AddPropertyAsync(HttpClient client, string country, string city, int stars)
    {
        var id = await AddPropertyIdAsync(client, country, city, stars);

        var detail = await client.GetAsync($"/api/properties/{id}");
        detail.StatusCode.Should().Be(HttpStatusCode.OK, await detail.Content.ReadAsStringAsync());
        return (await detail.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("createdAt").GetDateTimeOffset();
    }
}
