using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Audit;
using Pragmatic.Persistence.Repository;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog.Entities;
using Showcase.Catalog.Enums;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.EntityPersistence;

/// <summary>
///     <c>[Freezable]</c> over HTTP (#1139): <c>Amenity</c> is frozen through the scaffolded <c>POST /api/catalog/amenities/{id}/freeze</c>,
///     and then every write path to it answers 409 RECORD_FROZEN, the hand-written ones included, until it is unfrozen.
/// </summary>
/// <remarks>
///     The writer holds the amenity's permissions one by one: <c>catalog.*</c>, which the default client carries, includes
///     <c>catalog.amenity.write-frozen</c>, the permission that writes past a freeze.
/// </remarks>
public class AFrozenRecordRefusesEveryWriteTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private const string Scaffolded = "/api/catalog/amenities";

    private static readonly string[] Writer =
    [
        "catalog.amenity.read", "catalog.amenity.create", "catalog.amenity.update", "catalog.amenity.delete",
        "catalog.amenity.freeze", "catalog.amenity.unfreeze",
    ];

    [Fact]
    public async Task AFrozenAmenity_RefusesThePutThePatchAndTheDelete()
    {
        var writer = CreateClientWithPermissions(Writer);
        var id = await AnAmenityAsync();
        (await PostWithClientAsync(writer, $"{Scaffolded}/{id}/freeze", new { })).StatusCode.Should().Be(HttpStatusCode.OK);

        await RefusedAsync(await writer.PutAsJsonAsync($"/api/amenities/{id}", new { category = "Spa" }, JsonOptions));
        await RefusedAsync(await writer.PatchAsJsonAsync($"/api/amenities/{id}", new { patch = new { category = "Spa" } }, JsonOptions));
        await RefusedAsync(await writer.DeleteAsync($"/api/amenities/{id}"));
    }

    /// <summary>The control: unfrozen, the same writes go through, so the refusals above are the freeze's and not the writer's.</summary>
    [Fact]
    public async Task AnUnfrozenAmenity_TakesTheSameWrites()
    {
        var writer = CreateClientWithPermissions(Writer);
        var id = await AnAmenityAsync();
        (await PostWithClientAsync(writer, $"{Scaffolded}/{id}/freeze", new { })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PostWithClientAsync(writer, $"{Scaffolded}/{id}/unfreeze", new { })).StatusCode.Should().Be(HttpStatusCode.OK);

        var put = await writer.PutAsJsonAsync($"/api/amenities/{id}", new { category = "Spa" }, JsonOptions);
        put.IsSuccessStatusCode.Should().BeTrue(await put.Content.ReadAsStringAsync());
        var patch = await writer.PatchAsJsonAsync($"/api/amenities/{id}", new { patch = new { category = "Pool" } }, JsonOptions);
        patch.StatusCode.Should().Be(HttpStatusCode.OK, await patch.Content.ReadAsStringAsync());
        var delete = await writer.DeleteAsync($"/api/amenities/{id}");
        delete.IsSuccessStatusCode.Should().BeTrue(await delete.Content.ReadAsStringAsync());
    }

    /// <summary><c>[EditableWhenFrozen]</c>: the icon of a frozen amenity still changes, and its category does not.</summary>
    [Fact]
    public async Task AFrozenAmenity_TakesItsIconAndNothingElse()
    {
        var writer = CreateClientWithPermissions(Writer);
        var id = await AnAmenityAsync();
        (await PostWithClientAsync(writer, $"{Scaffolded}/{id}/freeze", new { })).StatusCode.Should().Be(HttpStatusCode.OK);

        var icon = await writer.PatchAsJsonAsync($"/api/amenities/{id}", new { patch = new { iconName = "pool" } }, JsonOptions);
        icon.StatusCode.Should().Be(HttpStatusCode.OK, await icon.Content.ReadAsStringAsync());
        await RefusedAsync(await writer.PatchAsJsonAsync($"/api/amenities/{id}", new { patch = new { iconName = "spa", category = "Spa" } }, JsonOptions));

        var amenity = await ReadAsync(id);
        amenity.IconName.Should().Be("pool");
        amenity.Category.Should().Be(AmenityCategory.General);
    }

    /// <summary>The freeze stamps itself: when, and by whom; the unfreeze clears both.</summary>
    [Fact]
    public async Task TheFreeze_StampsWhenAndWho_AndTheUnfreezeClearsThem()
    {
        var writer = CreateClientAsWithPermissions("freezer-1", "Freezer", Writer);
        var id = await AnAmenityAsync();

        (await PostWithClientAsync(writer, $"{Scaffolded}/{id}/freeze", new { })).StatusCode.Should().Be(HttpStatusCode.OK);
        var frozen = await ReadAsync(id);
        frozen.IsFrozen.Should().BeTrue();
        frozen.FrozenAt.Should().NotBeNull();
        frozen.FrozenBy.Should().Be("freezer-1");

        (await PostWithClientAsync(writer, $"{Scaffolded}/{id}/unfreeze", new { })).StatusCode.Should().Be(HttpStatusCode.OK);
        var unfrozen = await ReadAsync(id);
        unfrozen.IsFrozen.Should().BeFalse();
        unfrozen.FrozenAt.Should().BeNull();
        unfrozen.FrozenBy.Should().BeNull();
    }

    /// <summary>The freeze is its own permission: a caller who may update an amenity may not freeze it.</summary>
    [Fact]
    public async Task FreezingWithoutTheFreezePermission_IsForbidden()
    {
        var updater = CreateClientWithPermissions("catalog.amenity.read", "catalog.amenity.update");
        var id = await AnAmenityAsync();

        (await PostWithClientAsync(updater, $"{Scaffolded}/{id}/freeze", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>
    ///     The bypass: a caller holding <c>catalog.amenity.write-frozen</c> writes the frozen amenity, and the trail records that the freeze was
    ///     walked past, by whom and under which permission.
    /// </summary>
    [Fact]
    public async Task TheWriteFrozenPermission_WritesPastTheFreeze_AndTheTrailRecordsIt()
    {
        var writer = CreateClientWithPermissions(Writer);
        var bypasser = CreateClientAsWithPermissions("bypasser-1", "Bypasser", [.. Writer, "catalog.amenity.write-frozen"]);
        var id = await AnAmenityAsync();
        (await PostWithClientAsync(writer, $"{Scaffolded}/{id}/freeze", new { })).StatusCode.Should().Be(HttpStatusCode.OK);

        var put = await bypasser.PutAsJsonAsync($"/api/amenities/{id}", new { category = "Spa" }, JsonOptions);

        put.IsSuccessStatusCode.Should().BeTrue(await put.Content.ReadAsStringAsync());
        (await ReadAsync(id)).Category.Should().Be(AmenityCategory.Spa);

        using var scope = Services.CreateScope();
        var entries = (await scope.ServiceProvider.GetRequiredService<IAuditTrailReader>()
            .QueryAsync(new AuditQuery { TargetType = nameof(Amenity), TargetId = id.ToString() })).Entries;
        var bypass = entries.Should().ContainSingle(e => e.Operation == AuditedChange.FrozenWriteBypassed).Subject;
        bypass.ActorRef.Should().Be("bypasser-1");
        bypass.Detail.Should().Contain("permission=catalog.amenity.write-frozen");
    }

    private async Task<Guid> AnAmenityAsync()
    {
        var create = await PostAsync("/api/amenities", new { name = $"FRZ-{Guid.NewGuid():N}"[..18], category = "General", iconName = "wifi" });
        create.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Created);
        return (await create.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("id").GetGuid();
    }

    private async Task<Amenity> ReadAsync(Guid id)
    {
        using var scope = Services.CreateScope();
        var amenity = await scope.ServiceProvider.GetRequiredService<IReadRepository<Amenity>>().GetByIdAsync(id);
        amenity.Should().NotBeNull();
        return amenity!;
    }

    private static async Task RefusedAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.Conflict, body);
        using var problem = JsonDocument.Parse(body);
        problem.RootElement.GetProperty("code").GetString().Should().Be("RECORD_FROZEN");
    }
}
