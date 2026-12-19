using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pragmatic.Testing.Assertions;

namespace Showcase.IntegrationTests.Authorization;

/// <summary>
///     A collection projected under a row the caller sees: a facility's detail, with its inspections. Its own file, because the documents engine
///     keeps a relation as its key and refuses the query that projects it (PRAG3108), so that engine's suite leaves this file out.
/// </summary>
public partial class RowVisibilityByTheCallerTests
{
    [Fact]
    public async Task ACollectionProjectedUnderAVisibleRow_KeepsOnlyTheVisibleChildren()
    {
        var (organization, department, site) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var facility = await CreateFacilityAsync(organization, null, department);
        var mine = await CreateInspectionAsync(facility, organization, site, department);
        await CreateInspectionAsync(facility, organization, Guid.NewGuid(), department);
        using var caller = Caller([organization], [site], [department]);

        var response = await caller.GetAsync($"/api/catalog/facilities/{facility}/detail");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var detail = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);

        detail.GetProperty("inspections").EnumerateArray().Select(i => i.GetProperty("id").GetGuid())
            .Should().BeEquivalentTo([mine], "an inspection of another site is hidden under a facility the caller sees, as it is at the root");
    }

    private async Task<Guid> CreateFacilityAsync(Guid organization, Guid? site, Guid department)
        => await CreateAsync("/api/catalog/facilities",
            new { name = $"Facility {Guid.NewGuid():N}"[..20], organizationId = organization, siteId = site, departmentId = department });

    private async Task<Guid> CreateInspectionAsync(Guid facility, Guid organization, Guid? site, Guid department)
        => await CreateAsync("/api/catalog/inspections",
            new { facilityId = facility, note = $"Inspection {Guid.NewGuid():N}"[..20], organizationId = organization, siteId = site, departmentId = department });
}
