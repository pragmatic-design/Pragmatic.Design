using System.Net;
using System.Net.Http.Json;
using Pragmatic.Persistence.Associations;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog.Entities;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.EntityPersistence;

/// <summary>
///     <c>[Associates&lt;TParent, TChild&gt;]</c> (#1140) on <see cref="Highlight" />: one link table for a property's and a room type's amenities,
///     each link judged by the save, the one place every write goes through, on EF Core and on both engines.
/// </summary>
/// <remarks>Each test writes under a tenant of its own, so a link one test writes is never the overlap or the delete another one meets.</remarks>
public class AnAssociationIsJudgedByTheSaveTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private const string PropertyName = nameof(Property);
    private const string RoomTypeName = nameof(RoomType);
    private const string AmenityName = nameof(Amenity);

    [Fact]
    public async Task ALink_OfEachDeclaredPair_IsWritten()
    {
        var a = NewTenant();
        var property = await a.PropertyAsync();
        var roomType = await a.RoomTypeAsync(property);
        var amenity = await a.AmenityAsync();

        var fromProperty = await a.LinkAsync(PropertyName, property, AmenityName, amenity);
        var fromRoomType = await a.LinkAsync(RoomTypeName, roomType, AmenityName, amenity);

        (await a.ReadLinkAsync(fromProperty)).Should().NotBeNull();
        (await a.ReadLinkAsync(fromRoomType)).Should().NotBeNull();
    }

    [Fact]
    public async Task ALink_OfAPairNotDeclared_IsRefused()
    {
        var a = NewTenant();
        var property = await a.PropertyAsync();
        var amenity = await a.AmenityAsync();

        (await Associations.RefusalOfAsync(() => a.LinkAsync(AmenityName, amenity, PropertyName, property)))
            .Should().Be(AssociationRefusal.PairNotDeclared);
    }

    [Fact]
    public async Task ALink_ToADeletedRecord_IsRefused()
    {
        var a = NewTenant();
        var property = await a.PropertyAsync();
        var amenity = await a.AmenityAsync();
        await a.DeleteAsync<Amenity>(amenity);

        (await Associations.RefusalOfAsync(() => a.LinkAsync(PropertyName, property, AmenityName, amenity)))
            .Should().Be(AssociationRefusal.RecordNotFound);
    }

    [Fact]
    public async Task ALink_ToARecordTheCallerCannotSee_IsRefused()
    {
        var a = NewTenant();
        var b = NewTenant();
        var theirs = await b.PropertyAsync();
        var amenity = await a.AmenityAsync();

        (await Associations.RefusalOfAsync(() => a.LinkAsync(PropertyName, theirs, AmenityName, amenity)))
            .Should().Be(AssociationRefusal.RecordNotFound, "another tenant's property is outside the caller's filters");
    }

    [Fact]
    public async Task ALink_ToAFrozenRecord_IsRefused()
    {
        var a = NewTenant();
        var property = await a.PropertyAsync();
        var amenity = await a.AmenityAsync();
        var freeze = await a.Client.PostAsync($"/api/catalog/amenities/{amenity}/freeze", JsonContent.Create(new { }));
        freeze.StatusCode.Should().Be(HttpStatusCode.OK, await freeze.Content.ReadAsStringAsync());

        (await Associations.RefusalOfAsync(() => a.LinkAsync(PropertyName, property, AmenityName, amenity)))
            .Should().Be(AssociationRefusal.RecordFrozen);
    }

    [Fact]
    public async Task ALink_WhosePeriodMeetsAnotherOfTheSameRecordsAndPlacement_IsRefused()
    {
        var a = NewTenant();
        var property = await a.PropertyAsync();
        var amenity = await a.AmenityAsync();
        var start = Associations.Start;
        await a.LinkAsync(PropertyName, property, AmenityName, amenity, "headline", start, start.AddMonths(6));

        (await Associations.RefusalOfAsync(() => a.LinkAsync(PropertyName, property, AmenityName, amenity, "headline", start.AddMonths(3))))
            .Should().Be(AssociationRefusal.Overlapping, "an open-ended link starting inside the first one's period meets it");
    }

    /// <summary>The control of the overlap: another placement, or a period after the first one's, is another link.</summary>
    [Fact]
    public async Task ALink_OfAnotherPlacement_OrALaterPeriod_IsWritten()
    {
        var a = NewTenant();
        var property = await a.PropertyAsync();
        var amenity = await a.AmenityAsync();
        var start = Associations.Start;
        await a.LinkAsync(PropertyName, property, AmenityName, amenity, "headline", start, start.AddMonths(6));

        var extra = await a.LinkAsync(PropertyName, property, AmenityName, amenity, "extra", start.AddMonths(3));
        var later = await a.LinkAsync(PropertyName, property, AmenityName, amenity, "headline", start.AddMonths(6));

        (await a.ReadLinkAsync(extra)).Should().NotBeNull();
        (await a.ReadLinkAsync(later)).Should().NotBeNull();
    }

    /// <summary><c>Refuse</c>, the default: an amenity a property still highlights is not deleted.</summary>
    [Fact]
    public async Task DeletingARecordStillLinked_WhenThePairRefuses_IsRefused()
    {
        var a = NewTenant();
        var property = await a.PropertyAsync();
        var amenity = await a.AmenityAsync();
        await a.LinkAsync(PropertyName, property, AmenityName, amenity);

        (await Associations.RefusalOfAsync(() => a.DeleteAsync<Amenity>(amenity))).Should().Be(AssociationRefusal.StillLinked);
    }

    /// <summary><c>Cascade</c>: deleting the property takes its highlights with it, in the same save.</summary>
    [Fact]
    public async Task DeletingARecord_WhenThePairCascades_RemovesItsLinks()
    {
        var a = NewTenant();
        var property = await a.PropertyAsync();
        var amenity = await a.AmenityAsync();
        var link = await a.LinkAsync(PropertyName, property, AmenityName, amenity);

        await a.DeleteAsync<Property>(property);

        (await a.ReadLinkAsync(link)).Should().BeNull();
    }

    /// <summary><c>Hide</c>: deleting the room type leaves its highlight, which the amenity's list no longer names.</summary>
    [Fact]
    public async Task DeletingARecord_WhenThePairHides_KeepsTheLink_AndTheListLeavesItOut()
    {
        var a = NewTenant();
        var property = await a.PropertyAsync();
        var roomType = await a.RoomTypeAsync(property);
        var amenity = await a.AmenityAsync();
        var link = await a.LinkAsync(RoomTypeName, roomType, AmenityName, amenity);
        (await a.ListAsync(AssociationSide.Child, AmenityName, amenity)).Should().ContainSingle(r => r.LinkId == link);

        await a.DeleteAsync<RoomType>(roomType);

        (await a.ReadLinkAsync(link)).Should().NotBeNull();
        (await a.ListAsync(AssociationSide.Child, AmenityName, amenity)).Should().BeEmpty();
    }

    /// <summary>The list is cut into pages of links, and names the other side of each.</summary>
    [Fact]
    public async Task TheLinksOfARecord_AreReadAPageAtATime()
    {
        var a = NewTenant();
        var property = await a.PropertyAsync();
        var amenities = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            amenities.Add(await a.AmenityAsync());
            await a.LinkAsync(PropertyName, property, AmenityName, amenities[i]);
        }

        var first = await a.ListAsync(AssociationSide.Parent, PropertyName, property, page: 1, pageSize: 2);
        var second = await a.ListAsync(AssociationSide.Parent, PropertyName, property, page: 2, pageSize: 2);

        first.Should().HaveCount(2);
        second.Should().HaveCount(1);
        first.Concat(second).Select(r => r.Id).Should().BeEquivalentTo(amenities);
        first.Concat(second).Should().OnlyContain(r => r.Type == AmenityName && (string?)r.Role == "headline");
    }

    private Associations NewTenant()
    {
        var tenant = $"hl-{Guid.NewGuid():N}"[..16];
        return new Associations(Services, CreateClientAs("highlights-user", tenantId: tenant), tenant);
    }
}
