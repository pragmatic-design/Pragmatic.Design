using Microsoft.Extensions.DependencyInjection;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Associations;
using Pragmatic.Persistence.Repository;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog;
using Showcase.Catalog.Entities;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.EntityPersistence;

/// <summary>
///     The read side of <see cref="Highlight" /> (#1140): an amenity's list names each property by its display name (<c>[HasDisplayName]</c>, which
///     the documents engine does not compose), read with the property, so a rename is seen at the next read.
/// </summary>
public class AnAssociationIsListedWithTheCurrentNameTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task TheList_NamesTheOtherSide_AsItIsNamedNow()
    {
        var tenant = $"hn-{Guid.NewGuid():N}"[..16];
        var a = new Associations(Services, CreateClientAs("highlights-user", tenantId: tenant), tenant);
        var property = await a.PropertyAsync("Harbour View");
        var amenity = await a.AmenityAsync();
        await a.LinkAsync(nameof(Property), property, nameof(Amenity), amenity);

        var before = (await a.ListAsync(AssociationSide.Child, nameof(Amenity), amenity)).Should().ContainSingle().Subject;
        before.DisplayName.Should().NotBeNull();
        before.DisplayName!["en"].Should().EndWith("Harbour View");

        await RenameAsync(tenant, property, "Lighthouse");

        var after = (await a.ListAsync(AssociationSide.Child, nameof(Amenity), amenity)).Should().ContainSingle().Subject;
        after.DisplayName!["en"].Should().EndWith("Lighthouse");
    }

    private async Task RenameAsync(string tenant, Guid id, string name)
    {
        using var scope = TenantScope.BeginScope(tenant);
        using var request = Services.CreateScope();
        var property = await request.ServiceProvider.GetRequiredService<IRepository<Property>>().GetByIdAsync(id)
                       ?? throw new InvalidOperationException($"no property {id}");
        property.SetName(name);
        await request.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(typeof(CatalogBoundary)).SaveChangesAsync();
    }
}
