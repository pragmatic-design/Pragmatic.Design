using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pragmatic.Audit;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.EntityPersistence;

/// <summary>
///     The history of an <c>[Audited]</c> entity, member by member (#1137), over HTTP: <c>Amenity</c> records <c>Name</c> in full, <c>Category</c> in
///     full for whoever holds <c>catalog.amenity.read-category-history</c>, and <c>IconName</c> only as changed; the generated
///     <c>GET /api/catalog/amenities/{id}/history</c> reads it back.
/// </summary>
/// <remarks>The same file runs on EF Core, the Sql engine and the documents engine: each writes the changes in its own save.</remarks>
public class AnAmenitysHistoryIsReadMemberByMemberTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private const string CategoryHistory = "catalog.amenity.read-category-history";

    private static readonly string[] Writer = ["catalog.amenity.read", "catalog.amenity.create", "catalog.amenity.update"];

    /// <summary>An update of two members reads back as exactly those two, each with its old and its new value.</summary>
    [Fact]
    public async Task TwoMembersUpdated_ReadBackAsThoseTwo_WithOldAndNewValues()
    {
        var writer = CreateClientWithPermissions(Writer);
        var (id, name) = await AnAmenityAsync(writer);
        var renamed = $"HST-{Guid.NewGuid():N}"[..18];

        var put = await writer.PutAsJsonAsync($"/api/amenities/{id}", new { name = renamed, category = "Spa" }, JsonOptions);
        put.IsSuccessStatusCode.Should().BeTrue(await put.Content.ReadAsStringAsync());

        var updated = Updates(await HistoryAsync(CreateClientWithPermissions("catalog.amenity.read", CategoryHistory), id));

        updated.Select(e => (Member(e), Old(e), New(e))).Should().BeEquivalentTo(
            [("Name", name, renamed), ("Category", "General", "Spa")]);
        updated.Should().AllSatisfy(e => e.GetProperty("valuesHidden").GetBoolean().Should().BeFalse());
    }

    /// <summary><c>IconName</c> is recorded without its value: the history says it changed, and not from what to what.</summary>
    [Fact]
    public async Task AMemberRecordedWithoutItsValue_ShowsTheChange_AndNoValue()
    {
        var writer = CreateClientWithPermissions(Writer);
        var (id, _) = await AnAmenityAsync(writer);

        var patch = await writer.PatchAsJsonAsync($"/api/amenities/{id}", new { patch = new { iconName = "pool" } }, JsonOptions);
        patch.StatusCode.Should().Be(HttpStatusCode.OK, await patch.Content.ReadAsStringAsync());

        var icon = Updates(await HistoryAsync(CreateClientWithPermissions("catalog.amenity.read", CategoryHistory), id)).Should().ContainSingle().Subject;
        Member(icon).Should().Be("IconName");
        Recorded(icon).Should().Be("ChangedOnly");
        Old(icon).Should().BeNull();
        New(icon).Should().BeNull();
    }

    /// <summary>
    ///     A reader without <c>catalog.amenity.read-category-history</c> reads that the category changed, without its values; the name, which
    ///     names no permission, it reads in full.
    /// </summary>
    [Fact]
    public async Task AReaderWithoutTheMembersPermission_ReadsChanged_WithoutTheValues()
    {
        var writer = CreateClientWithPermissions(Writer);
        var (id, name) = await AnAmenityAsync(writer);
        var renamed = $"HST-{Guid.NewGuid():N}"[..18];
        (await writer.PutAsJsonAsync($"/api/amenities/{id}", new { name = renamed, category = "Spa" }, JsonOptions)).IsSuccessStatusCode.Should().BeTrue();

        var updated = Updates(await HistoryAsync(CreateClientWithPermissions("catalog.amenity.read"), id));

        var category = updated.Should().ContainSingle(e => Member(e) == "Category").Subject;
        category.GetProperty("valuesHidden").GetBoolean().Should().BeTrue();
        Old(category).Should().BeNull();
        New(category).Should().BeNull();
        var renaming = updated.Should().ContainSingle(e => Member(e) == "Name").Subject;
        (Old(renaming), New(renaming)).Should().Be((name, renamed));
    }

    /// <summary>A deleted amenity is where a history is most often read: the soft delete hides the record from reads, not its history.</summary>
    [Fact]
    public async Task ADeletedAmenitysHistory_StillReads()
    {
        var writer = CreateClientWithPermissions([.. Writer, "catalog.amenity.delete"]);
        var (id, name) = await AnAmenityAsync(writer);
        var delete = await writer.DeleteAsync($"/api/amenities/{id}");
        delete.IsSuccessStatusCode.Should().BeTrue(await delete.Content.ReadAsStringAsync());

        var page = await HistoryAsync(CreateClientWithPermissions("catalog.amenity.read"), id);

        page.GetProperty("items").EnumerateArray().Should()
            .Contain(e => Member(e) == "Name" && New(e) == name, "the create's values are still the record's history");
    }

    /// <summary>The history is the record's: a caller who may not read amenities may not read it.</summary>
    [Fact]
    public async Task ACallerWhoMayNotReadTheAmenity_IsRefused()
    {
        var (id, _) = await AnAmenityAsync(CreateClientWithPermissions(Writer));

        var response = await CreateClientWithPermissions("booking.guest.read").GetAsync($"/api/catalog/amenities/{id}/history");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>A record nobody can see has no history to read: the route answers 404, not an empty page.</summary>
    [Fact]
    public async Task AnUnknownAmenity_IsNotFound()
    {
        var response = await CreateClientWithPermissions("catalog.amenity.read").GetAsync($"/api/catalog/amenities/{Guid.NewGuid()}/history");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound, await response.Content.ReadAsStringAsync());
    }

    private static async Task<(Guid Id, string Name)> AnAmenityAsync(HttpClient writer)
    {
        var name = $"HST-{Guid.NewGuid():N}"[..18];
        var create = await PostWithClientAsync(writer, "/api/amenities", new { name, category = "General", iconName = "wifi" });
        create.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Created);
        return ((await create.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("id").GetGuid(), name);
    }

    private static async Task<JsonElement> HistoryAsync(HttpClient reader, Guid id)
    {
        var response = await reader.GetAsync($"/api/catalog/amenities/{id}/history");
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    /// <summary>The changes of the updates: the create recorded the values it set too, and the tests are about what came after.</summary>
    private static List<JsonElement> Updates(JsonElement page)
        => page.GetProperty("items").EnumerateArray().Where(e => e.GetProperty("operation").GetString() == AuditedChange.EntityUpdated).ToList();

    private static string? Member(JsonElement entry) => entry.GetProperty("member").GetString();

    private static string? Old(JsonElement entry) => entry.TryGetProperty("oldValue", out var value) ? value.GetString() : null;

    private static string? New(JsonElement entry) => entry.TryGetProperty("newValue", out var value) ? value.GetString() : null;

    /// <summary>The kind of record, by name, whether the host writes enums as names or as numbers.</summary>
    private static string Recorded(JsonElement entry)
    {
        var recorded = entry.GetProperty("recorded");
        return recorded.ValueKind == JsonValueKind.String
            ? recorded.GetString()!
            : recorded.GetInt32() switch { 0 => "Values", 1 => "ChangedOnly", 2 => "Redacted", var other => other.ToString() };
    }
}
