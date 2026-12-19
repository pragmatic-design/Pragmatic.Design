using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Authorization;

/// <summary>
///     The rows a caller sees, by the organizations, sites and departments they work in (#1143): a row is the caller's when its
///     organization, its site and its department are among theirs, and a row with no site is everyone's in its organization and department.
/// </summary>
/// <remarks>
///     <para>
///         Every test works in organizations, sites and departments of its own, so the rows of the other tests, and of the other runs,
///         are not the caller's and a count is exact. The rows are written by <c>Client</c>, which holds <c>catalog.*</c> and with it the
///         <c>view-all</c> bypass of each entity; the caller holds the operations and not the bypass.
///     </para>
///     <para>
///         The caller's sets travel as claims (<c>X-User-Claims</c>), one claim per id: <c>organization</c>, <c>site</c>,
///         <c>department</c>.
///     </para>
/// </remarks>
public partial class RowVisibilityByTheCallerTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private static readonly string[] CallerPermissions =
    [
        "catalog.facility.read", "catalog.facility.create", "catalog.facility.update", "catalog.facility.delete",
        "catalog.inspection.read", "catalog.inspection.create", "catalog.inspection.update", "catalog.inspection.delete",
        "catalog.service-request.read", "catalog.service-request.create", "catalog.service-request.update", "catalog.service-request.delete",
    ];

    [Fact]
    public async Task ACaller_SeesTheRowsOfTheirSites_AndTheRowsWithNoSite_AndCountsOnlyThose()
    {
        var (organization, department, site, otherSite) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var mine = await CreateServiceRequestAsync(organization, site, department);
        var everyones = await CreateServiceRequestAsync(organization, null, department);
        await CreateServiceRequestAsync(organization, otherSite, department);
        await CreateServiceRequestAsync(organization, site, Guid.NewGuid());
        await CreateServiceRequestAsync(Guid.NewGuid(), site, department);
        using var caller = Caller([organization], [site], [department]);

        var page = await ListAsync(caller, "/api/catalog/service-requests");

        Ids(page).Should().BeEquivalentTo([mine, everyones],
            "the rows of the caller's site, and the one with no site; not another site's, another department's or another organization's");
        page.GetProperty("totalCount").GetInt32().Should().Be(2, "the count is of the rows the caller sees, not of the table");
    }

    [Fact]
    public async Task ACallerWithNoSite_SeesOnlyTheRowsWithNoSite()
    {
        var (organization, department) = (Guid.NewGuid(), Guid.NewGuid());
        await CreateServiceRequestAsync(organization, Guid.NewGuid(), department);
        var everyones = await CreateServiceRequestAsync(organization, null, department);
        using var caller = Caller([organization], [], [department]);

        var page = await ListAsync(caller, "/api/catalog/service-requests");

        Ids(page).Should().BeEquivalentTo([everyones], "a caller of no site sees what belongs to no site, and nothing more");
    }

    [Fact]
    public async Task ARowOfAnotherSite_IsNotFoundByItsId()
    {
        var (organization, department) = (Guid.NewGuid(), Guid.NewGuid());
        var theirs = await CreateServiceRequestAsync(organization, Guid.NewGuid(), department);
        var mine = await CreateServiceRequestAsync(organization, null, department);
        using var caller = Caller([organization], [Guid.NewGuid()], [department]);

        (await caller.GetAsync($"/api/catalog/service-requests/{mine}")).StatusCode.Should().Be(HttpStatusCode.OK, "the control: a row of no site is the caller's");
        (await caller.GetAsync($"/api/catalog/service-requests/{theirs}")).StatusCode.Should().Be(HttpStatusCode.NotFound,
            "a row the caller may not see does not exist for them, even by its id");
    }

    [Fact]
    public async Task ARowOfAnotherSite_CannotBeUpdatedOrDeleted()
    {
        var (organization, department) = (Guid.NewGuid(), Guid.NewGuid());
        var theirs = await CreateServiceRequestAsync(organization, Guid.NewGuid(), department);
        var mine = await CreateServiceRequestAsync(organization, null, department);
        using var caller = Caller([organization], [Guid.NewGuid()], [department]);

        (await caller.PutAsJsonAsync($"/api/catalog/service-requests/{mine}", new { subject = "Mine, renamed" }))
            .StatusCode.Should().Be(HttpStatusCode.OK, "the control: the caller may write a row they see");

        (await caller.PutAsJsonAsync($"/api/catalog/service-requests/{theirs}", new { subject = "Renamed by a stranger" }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound, "a write loads the row as a read does, and the row is not the caller's");
        (await caller.DeleteAsync($"/api/catalog/service-requests/{theirs}"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound, "nor may they delete it");

        var kept = await Client.GetFromJsonAsync<JsonElement>($"/api/catalog/service-requests/{theirs}", JsonOptions);
        kept.GetProperty("subject").GetString().Should().StartWith("Request", "the row is as it was");
    }

    [Fact]
    public async Task ACallerHoldingViewAll_SeesEveryRow()
    {
        var (organization, department) = (Guid.NewGuid(), Guid.NewGuid());
        var one = await CreateServiceRequestAsync(organization, Guid.NewGuid(), department);
        var other = await CreateServiceRequestAsync(organization, Guid.NewGuid(), department);
        using var caller = Caller([organization], [], [department], "catalog.service-request.view-all");

        (await caller.GetAsync($"/api/catalog/service-requests/{one}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await caller.GetAsync($"/api/catalog/service-requests/{other}")).StatusCode.Should().Be(HttpStatusCode.OK,
            "view-all lifts the rule, as it lifts ownership");
    }

    private HttpClient Caller(Guid[] organizations, Guid[] sites, Guid[] departments, params string[] extraPermissions)
    {
        var client = CreateClientAsWithPermissions($"visibility-{Guid.NewGuid():N}", "Visibility caller", [.. CallerPermissions, .. extraPermissions]);
        var claims = organizations.Select(o => $"organization={o}")
            .Concat(sites.Select(s => $"site={s}"))
            .Concat(departments.Select(d => $"department={d}"));
        client.DefaultRequestHeaders.Add("X-User-Claims", string.Join(",", claims));
        return client;
    }

    private async Task<Guid> CreateServiceRequestAsync(Guid organization, Guid? site, Guid department)
        => await CreateAsync("/api/catalog/service-requests",
            new { subject = $"Request {Guid.NewGuid():N}"[..20], organizationId = organization, siteId = site, departmentId = department });

    private async Task<Guid> CreateAsync(string url, object body)
    {
        var response = await Client.PostAsJsonAsync(url, body);
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
        var created = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        return created.GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> ListAsync(HttpClient caller, string url)
    {
        var response = await caller.GetAsync($"{url}?pageSize=100");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
    }

    private static Guid[] Ids(JsonElement page)
        => [.. page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid())];
}
