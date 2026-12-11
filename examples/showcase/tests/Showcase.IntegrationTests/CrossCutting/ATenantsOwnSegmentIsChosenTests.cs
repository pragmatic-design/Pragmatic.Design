using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Repository;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog.Entities;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.CrossCutting;

/// <summary>
///     A member marked <c>[TenantOptions("segment")]</c>: each tenant lists its own keys under <c>/api/catalog/options</c>, and a write
///     chooses only among them.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="Property.Segment" /> is the member. The options are written through the endpoints the generator publishes for the
///         boundary's option table, and the property is written through its own create and update; nothing here reaches the table by hand.
///     </para>
///     <para>
///         ⚠️ <b>Choosing is not keeping.</b> A property whose segment is retired afterwards keeps it, and an update that sends it back
///         unchanged passes: the lookup runs only for a key the write would change.
///     </para>
/// </remarks>
public class ATenantsOwnSegmentIsChosenTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private static string NewKey() => $"seg-{Guid.NewGuid():N}"[..20];

    private async Task<Guid> AddOptionAsync(string key, HttpClient? client = null)
    {
        var response = await (client ?? Client).PostAsJsonAsync("/api/catalog/options", new
        {
            set = "segment",
            key,
            label = new Dictionary<string, string> { ["en"] = key },
            order = 1,
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetGuid();
    }

    private async Task<HttpResponseMessage> CreatePropertyAsync(string segment)
        => await PostAsync("/api/properties", new
        {
            code = $"SEG{Guid.NewGuid():N}"[..12],
            name = "Segment Property",
            city = "Rimini",
            country = "IT",
            starRating = 3,
            segment,
        });

    [Fact]
    public async Task AListedKey_IsWritten()
    {
        var key = NewKey();
        await AddOptionAsync(key);

        var response = await CreatePropertyAsync(key);

        response.EnsureSuccessStatusCode();
        (await SegmentOfAsync(await IdOfAsync(response))).Should().Be(key);
    }

    [Fact]
    public async Task AKeyTheTenantHasNotListed_IsRefused()
    {
        var response = await CreatePropertyAsync(NewKey());

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync()).Should().Contain("validation.option.unknown");
    }

    [Fact]
    public async Task AKeyAnotherTenantListed_IsRefused()
    {
        var key = NewKey();
        await AddOptionAsync(key, CreateClientAs("other-tenant-user", tenantId: "other-tenant"));

        var response = await CreatePropertyAsync(key);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync()).Should().Contain("validation.option.unknown");
    }

    [Fact]
    public async Task ARetiredKey_IsRefusedOnAnUpdate_AndThePropertyKeepsItsSegment()
    {
        var kept = NewKey();
        var retired = NewKey();
        await AddOptionAsync(kept);
        await RetireAsync(await AddOptionAsync(retired));
        var id = await IdOfAsync(await CreatePropertyAsync(kept));

        var refused = await PutAsync($"/api/properties/{id}", new { id, segment = retired });

        refused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("validation.option.inactive");
        (await SegmentOfAsync(id)).Should().Be(kept, "a refused write leaves nothing behind");
    }

    [Fact]
    public async Task APropertyWhoseSegmentIsRetired_StaysWritable()
    {
        var key = NewKey();
        var option = await AddOptionAsync(key);
        var id = await IdOfAsync(await CreatePropertyAsync(key));
        await RetireAsync(option);

        var sentBack = await PutAsync($"/api/properties/{id}", new { id, name = "Kept", segment = key });
        sentBack.EnsureSuccessStatusCode();
        var leftOut = await PutAsync($"/api/properties/{id}", new { id, name = "Kept again" });
        leftOut.EnsureSuccessStatusCode();

        (await SegmentOfAsync(id)).Should().Be(key, "the property keeps the segment it held");
    }

    [Fact]
    public async Task AKeyListedTwiceInASet_IsAConflict_ButAnotherTenantMayListIt()
    {
        var key = NewKey();
        await AddOptionAsync(key);

        var again = await Client.PostAsJsonAsync("/api/catalog/options", new { set = "segment", key, label = new Dictionary<string, string>() });

        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        await AddOptionAsync(key, CreateClientAs("other-tenant-user", tenantId: "other-tenant"));
    }

    [Fact]
    public async Task TheSet_IsListedInItsOrder_ForItsTenantOnly()
    {
        var first = NewKey();
        var second = NewKey();
        await Client.PostAsJsonAsync("/api/catalog/options", new { set = "listing", key = second, label = new Dictionary<string, string>(), order = 2 });
        await Client.PostAsJsonAsync("/api/catalog/options", new { set = "listing", key = first, label = new Dictionary<string, string>(), order = 1 });
        await CreateClientAs("other-tenant-user", tenantId: "other-tenant")
            .PostAsJsonAsync("/api/catalog/options", new { set = "listing", key = NewKey(), label = new Dictionary<string, string>(), order = 0 });

        var response = await Client.GetAsync("/api/catalog/options/listing");

        response.EnsureSuccessStatusCode();
        var items = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("items")
            .EnumerateArray().Select(static i => i.GetProperty("key").GetString()).ToList();
        items.Should().Equal(first, second);
    }

    private async Task RetireAsync(Guid optionId)
    {
        var response = await PutAsync($"/api/catalog/options/{optionId}", new { active = false });
        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());
    }

    private static async Task<Guid> IdOfAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>The segment the property holds, read back through the repository rather than from the response the write sent.</summary>
    private async Task<string?> SegmentOfAsync(Guid id)
    {
        using var tenant = TenantScope.BeginScope("test-tenant");
        using var scope = Services.CreateScope();
        var property = await scope.ServiceProvider.GetRequiredService<IReadRepository<Property>>().GetByIdAsync(id);
        return (property ?? throw new InvalidOperationException($"no property {id}")).Segment;
    }
}
