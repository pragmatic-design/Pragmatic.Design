using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Endpoints;

/// <summary>
///     The catalogue's users' profile data (#1144), <c>[EnableUserData]</c> on <c>CatalogBoundary</c>: saved grid layouts at
///     <c>/api/catalog/user-data</c>, each user's own unless shared read-only, and applied to the properties grid when a request names one.
/// </summary>
/// <remarks>
///     Each test works on a target of its own, so the documents other tests save never reach its lists.
/// </remarks>
public class UserDataTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private const string Layouts = "/api/catalog/user-data/grid-layout";
    private const string Documents = "/api/catalog/user-data/documents";
    private const string Grid = "/api/properties/devexpress";

    [Fact]
    public async Task ThreeLayoutsOfOneGrid_AreListedForTheirOwner_WithOneDefault_AndForNobodyElse()
    {
        var target = Target();
        var owner = CreateClientAs($"ud-owner-{Guid.NewGuid():N}");
        var compact = await SaveAsync(owner, target, "Compact", isDefault: false);
        var wide = await SaveAsync(owner, target, "Wide", isDefault: true);
        var stars = await SaveAsync(owner, target, "By stars", isDefault: false);

        var listed = await ListAsync(owner, target);
        listed.Select(e => e.GetProperty("name").GetString()).Should().BeEquivalentTo(["By stars", "Compact", "Wide"]);
        listed.Where(e => e.GetProperty("isDefault").GetBoolean()).Select(e => e.GetProperty("id").GetGuid()).Should().Equal([wide]);
        listed.Should().OnlyContain(e => !e.GetProperty("readOnly").GetBoolean());

        var byDefault = await owner.GetAsync($"{Layouts}/default?target={target}");
        byDefault.StatusCode.Should().Be(HttpStatusCode.OK, await byDefault.Content.ReadAsStringAsync());
        (await byDefault.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("id").GetGuid().Should().Be(wide);

        var stranger = CreateClientAs($"ud-stranger-{Guid.NewGuid():N}");
        (await ListAsync(stranger, target)).Should().BeEmpty();
        foreach (var id in new[] { compact, wide, stars })
            (await stranger.GetAsync($"{Documents}/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>A second default takes the place of the first: a user has one default layout of a grid.</summary>
    [Fact]
    public async Task ANewDefault_ClearsThePreviousOne()
    {
        var target = Target();
        var owner = CreateClientAs($"ud-owner-{Guid.NewGuid():N}");
        await SaveAsync(owner, target, "First", isDefault: true);
        var second = await SaveAsync(owner, target, "Second", isDefault: true);

        var defaults = (await ListAsync(owner, target)).Where(e => e.GetProperty("isDefault").GetBoolean()).ToList();

        defaults.Select(e => e.GetProperty("id").GetGuid()).Should().Equal([second]);
    }

    [Fact]
    public async Task ALayoutSharedWithARole_IsListedForAMemberOfThatRole_ReadOnly()
    {
        var target = Target();
        var role = $"planner-{Guid.NewGuid():N}"[..16];
        var owner = CreateClientAs($"ud-owner-{Guid.NewGuid():N}");
        var shared = await SaveAsync(owner, target, "Team layout", isDefault: false);

        var share = await owner.PostAsJsonAsync($"{Documents}/{shared}/share", new { role }, JsonOptions);
        share.StatusCode.Should().Be(HttpStatusCode.OK, await share.Content.ReadAsStringAsync());

        var member = CreateClientAs($"ud-member-{Guid.NewGuid():N}");
        member.DefaultRequestHeaders.Add("X-User-Roles", role);
        var listed = await ListAsync(member, target);
        listed.Select(e => e.GetProperty("id").GetGuid()).Should().Equal([shared]);
        listed[0].GetProperty("readOnly").GetBoolean().Should().BeTrue();

        // Read-only: the member can neither change nor delete it.
        (await member.PutAsJsonAsync($"{Documents}/{shared}", new { name = "Mine now" }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await member.DeleteAsync($"{Documents}/{shared}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // The control: a user outside the role does not see it.
        var outsider = CreateClientAs($"ud-outsider-{Guid.NewGuid():N}");
        outsider.DefaultRequestHeaders.Add("X-User-Roles", "someone-else");
        (await ListAsync(outsider, target)).Should().BeEmpty();
    }

    /// <summary>Sharing shows a document to others: it asks for a permission of its own, which saving does not.</summary>
    [Fact]
    public async Task WithoutTheSharePermission_SharingIsForbidden()
    {
        var target = Target();
        var userId = $"ud-owner-{Guid.NewGuid():N}";
        var owner = CreateClientAs(userId);
        var id = await SaveAsync(owner, target, "Private", isDefault: false);
        var withoutShare = CreateClientAsWithPermissions(userId, "Owner", "catalog.property.read");

        var response = await withoutShare.PostAsJsonAsync($"{Documents}/{id}/share", new { role = "planner" }, JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AGridRequestThatNamesALayout_GetsItsFilterAndSort()
    {
        var city = $"Ud{Guid.NewGuid():N}"[..12];
        var two = await SeedPropertyAsync(city, starRating: 2);
        var five = await SeedPropertyAsync(city, starRating: 5);
        var four = await SeedPropertyAsync(city, starRating: 4);
        await SeedPropertyAsync($"Other{Guid.NewGuid():N}"[..12], starRating: 5);
        var layout = await SaveAsync(Client, Target(), "Four stars up", isDefault: false, new
        {
            columns = new[] { new { field = "code" }, new { field = "stars" } },
            sort = new[] { new { field = "stars", desc = true } },
            filter = new object[] { "stars", ">=", 4 },
        });

        // The layout's filter ANDed with the request's (the city), and its sort, since the request has none.
        var codes = await CodesAsync(new { layout, filter = new object[] { "city", "=", city } });
        codes.Should().Equal([five, four]);

        // A sort in the request wins over the layout's; the layout's filter still applies.
        codes = await CodesAsync(new { layout, filter = new object[] { "city", "=", city }, sort = new[] { new { selector = "stars", desc = false } } });
        codes.Should().Equal([four, five]);

        // The control: without the layout the same request reads every row of the city.
        (await CodesAsync(new { filter = new object[] { "city", "=", city } })).Should().BeEquivalentTo([two, four, five]);
    }

    /// <summary>A layout the caller cannot see is not applied, and not silently ignored either: the request is not found.</summary>
    [Fact]
    public async Task AGridRequestThatNamesSomeoneElsesLayout_IsNotFound()
    {
        var owner = CreateClientAs($"ud-owner-{Guid.NewGuid():N}");
        var layout = await SaveAsync(owner, Target(), "Theirs", isDefault: false);

        var response = await PostAsync(Grid, new { loadOptions = new { layout } });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AKindTheApplicationDoesNotKnow_OrAPayloadThatIsNotOne_IsRefused()
    {
        var unknown = await Client.PostAsJsonAsync("/api/catalog/user-data/no-such-kind",
            new { target = Target(), name = "x", payload = new { } }, JsonOptions);
        unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var malformed = await Client.PostAsJsonAsync(Layouts,
            new { target = Target(), name = "x", payload = new { columns = "not a list" } }, JsonOptions);
        malformed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static string Target() => $"grid-{Guid.NewGuid():N}";

    private static async Task<Guid> SaveAsync(HttpClient client, string target, string name, bool isDefault, object? payload = null)
    {
        var response = await client.PostAsJsonAsync(Layouts, new
        {
            target,
            name,
            isDefault,
            payload = payload ?? new { columns = new[] { new { field = "name", width = 200 } } },
        }, JsonOptions);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("id").GetGuid();
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient client, string target)
    {
        var response = await client.GetAsync($"{Layouts}?target={target}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return [.. (await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).EnumerateArray()];
    }

    private async Task<List<string?>> CodesAsync(object loadOptions)
    {
        var response = await PostAsync(Grid, new { loadOptions });
        // A POST endpoint answers 201, as TheGridInItsOwnFormatTests accepts.
        response.StatusCode.Should().BeOneOf([HttpStatusCode.OK, HttpStatusCode.Created]);
        var page = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        return [.. page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("code").GetString())];
    }

    private async Task<string> SeedPropertyAsync(string city, int starRating)
    {
        var code = $"UD-{Guid.NewGuid():N}"[..12];
        var response = await PostAsync("/api/properties", new
        {
            code,
            name = $"UD-{Guid.NewGuid():N}"[..20],
            city,
            country = "IT",
            starRating,
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return code;
    }
}
