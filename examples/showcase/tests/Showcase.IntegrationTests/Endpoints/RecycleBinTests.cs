using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Endpoints;

/// <summary>
///     The catalogue's recycle bin, over HTTP: <c>[RecycleBin]</c> on <c>CatalogBoundary</c> lists what the boundary deleted, of every type,
///     and gives a row back through the restore of its own type.
/// </summary>
/// <remarks>
///     Each test writes under a tenant of its own. That isolates properties, which are tenant entities, and not room types, which in the
///     Showcase are not (<c>RoomType</c> is an <c>IEntity</c> alone): every tenant reads every room type, in the bin as in its own read. So the
///     tests assert on the rows they wrote, and never that the bin holds nothing else.
/// </remarks>
public class RecycleBinTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private const string Bin = "/api/catalog/recycle-bin";

    /// <summary>
    ///     A property and a room type of another property, deleted: both are in the bin, with who deleted them and when; restoring the room type
    ///     takes it out and brings it back to its own read.
    /// </summary>
    /// <remarks>
    ///     The property's own room type is deleted with it by the cascade, and is not listed: it comes back with the property, and on its own
    ///     its restore would be refused while the property is deleted.
    /// </remarks>
    [Fact]
    public async Task TwoTypesDeleted_AreListedWithWhoAndWhen_AndOneIsRestored()
    {
        var client = CreateClientAs("bin-user", "Bin User", Tenant());
        var (propertyId, cascadedRoomTypeId) = await CreatePropertyWithRoomType(client);
        var (_, roomTypeId) = await CreatePropertyWithRoomType(client);
        var before = DateTimeOffset.UtcNow.AddSeconds(-5);

        (await client.DeleteAsync($"/api/catalog/room-types/{roomTypeId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.DeleteAsync($"/api/properties/{propertyId}")).IsSuccessStatusCode.Should().BeTrue();

        var listed = (await ReadBin(client)).GetProperty("items").EnumerateArray().ToList();
        var items = listed.Where(i => i.GetProperty("id").GetGuid() == propertyId || i.GetProperty("id").GetGuid() == roomTypeId).ToList();

        items.Select(i => (i.GetProperty("type").GetString(), i.GetProperty("id").GetGuid())).Should()
            .BeEquivalentTo([("Property", propertyId), ("RoomType", roomTypeId)]);
        listed.Should().NotContain(i => i.GetProperty("id").GetGuid() == cascadedRoomTypeId, "a row deleted with its parent comes back with it");
        foreach (var item in items)
        {
            item.GetProperty("deletedBy").GetString().Should().Be("bin-user");
            item.GetProperty("deletedAt").GetDateTimeOffset().Should().BeAfter(before);
            item.GetProperty("restorable").GetBoolean().Should().BeTrue();
            // The name is the row's key until a type can say how it is called (#1136).
            item.GetProperty("name").GetString().Should().Be(item.GetProperty("id").GetGuid().ToString());
        }

        var otherTenant = CreateClientAs("bin-user", "Bin User", Tenant());
        (await ReadBin(otherTenant)).GetProperty("items").EnumerateArray().Should()
            .NotContain(i => i.GetProperty("id").GetGuid() == propertyId, "the bin lifts the soft delete, not the tenant");

        var restored = await client.PostAsync($"{Bin}/RoomType/{roomTypeId}/restore", null);

        restored.StatusCode.Should().Be(HttpStatusCode.NoContent, await restored.Content.ReadAsStringAsync());
        var after = (await ReadBin(client)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
        after.Should().NotContain(roomTypeId, "the restored row is out of the bin");
        after.Should().Contain(propertyId, "and the other is still there");
        (await client.GetAsync($"/api/catalog/room-types/{roomTypeId}")).StatusCode.Should().Be(HttpStatusCode.OK, "and back in its own read");
    }

    /// <summary>The list shows only the types the caller may read, and a caller who may read none of them is refused.</summary>
    [Fact]
    public async Task ACallerWhoMayReadNoneOfTheTypes_IsRefused()
    {
        var tenant = Tenant();
        var owner = CreateClientAs("bin-owner", "Bin Owner", tenant);
        var (_, roomTypeId) = await CreatePropertyWithRoomType(owner);
        (await owner.DeleteAsync($"/api/catalog/room-types/{roomTypeId}")).StatusCode.Should().Be(HttpStatusCode.OK);

        var outsider = WithTenant(CreateClientWithPermissions("booking.guest.read"), tenant);
        var roomTypeReader = WithTenant(CreateClientWithPermissions("catalog.room-type.read"), tenant);
        var propertyReader = WithTenant(CreateClientWithPermissions("catalog.property.read"), tenant);

        (await outsider.GetAsync(Bin)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadBin(roomTypeReader)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should()
            .Contain(roomTypeId, "the control: one who may read room types sees the deleted room type");
        (await ReadBin(propertyReader)).GetProperty("items").EnumerateArray().Should()
            .BeEmpty("one who may read properties only is not shown a room type, and this tenant deleted no property");
    }

    /// <summary>A restore from the bin is the type's own restore, with its own permission: reading the bin is not enough to empty it.</summary>
    [Fact]
    public async Task ARestoreFromTheBin_AsksForTheTypesRestorePermission()
    {
        var tenant = Tenant();
        var owner = CreateClientAs("bin-owner", "Bin Owner", tenant);
        var (_, roomTypeId) = await CreatePropertyWithRoomType(owner);
        (await owner.DeleteAsync($"/api/catalog/room-types/{roomTypeId}")).StatusCode.Should().Be(HttpStatusCode.OK);

        var reader = WithTenant(CreateClientWithPermissions("catalog.room-type.read"), tenant);
        var restorer = WithTenant(CreateClientWithPermissions("catalog.room-type.read", "catalog.room-type.restore"), tenant);

        (await reader.PostAsync($"{Bin}/RoomType/{roomTypeId}/restore", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await restorer.PostAsync($"{Bin}/RoomType/{roomTypeId}/restore", null)).StatusCode.Should()
            .Be(HttpStatusCode.NoContent, "the control: with the room type's restore permission it is given back");
    }

    /// <summary>A type the bin does not hold is not found, and a type filter that names none is refused.</summary>
    [Fact]
    public async Task ATypeTheBinDoesNotHold_IsNotFoundOrRefused()
    {
        var client = CreateClientAs("bin-user", "Bin User", Tenant());

        (await client.PostAsync($"{Bin}/Reservation/{Guid.NewGuid()}/restore", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync($"{Bin}?type=Reservation")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static string Tenant() => $"bin-{Guid.NewGuid():N}"[..20];

    private static HttpClient WithTenant(HttpClient client, string tenant)
    {
        client.DefaultRequestHeaders.Remove("X-Tenant-Id");
        client.DefaultRequestHeaders.Add("X-Tenant-Id", tenant);
        return client;
    }

    private static async Task<JsonElement> ReadBin(HttpClient client)
    {
        var response = await client.GetAsync($"{Bin}?pageSize=200");
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body).RootElement;
    }

    private static async Task<(Guid PropertyId, Guid RoomTypeId)> CreatePropertyWithRoomType(HttpClient client)
    {
        var propertyResponse = await client.PostAsJsonAsync("/api/properties", new
        {
            code = $"RB-{Guid.NewGuid():N}"[..12],
            name = "Recycle Bin Hotel",
            city = "Bologna",
            country = "IT",
            starRating = 3,
        }, JsonOptions);
        var property = await ReadCreated(propertyResponse);

        var roomTypeResponse = await client.PostAsJsonAsync("/api/room-types", new
        {
            propertyId = property.GetProperty("id").GetGuid(),
            name = "Binned Suite",
            code = $"B{Guid.NewGuid():N}"[..6],
            maxOccupancy = 2,
            baseRate = 120.00m,
            currency = "EUR",
            totalRooms = 4,
        }, JsonOptions);
        var roomType = await ReadCreated(roomTypeResponse);

        return (property.GetProperty("id").GetGuid(), roomType.GetProperty("id").GetGuid());
    }

    private static async Task<JsonElement> ReadCreated(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(body);
        return JsonDocument.Parse(body).RootElement;
    }
}
