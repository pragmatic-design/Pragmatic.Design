using Microsoft.Extensions.DependencyInjection;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Repository;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog.Entities;
using Showcase.Catalog.Enums;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.EntityPersistence;

/// <summary>
///     <c>BulkInsertAsync</c> and <c>BulkUpsertAsync</c> through the repository the generator wrote, over the real database.
/// </summary>
/// <remarks>
///     <para>
///         The descriptor those two methods hand the bulk executor is generated too, and it named only the properties the entity
///         declares: never the key, nor any column a trait or a relation adds. An insert then left out <c>PersistenceId</c>, the audit
///         and soft-delete columns and the foreign keys, and an upsert by primary key had nothing to match on. The executor's own
///         tests never saw it, because they wrote their descriptors by hand.
///     </para>
///     <para>
///         <see cref="Amenity" /> carries a value object, a list, an enum and the soft-delete columns; <see cref="Property" /> the audit
///         columns, a tenant, an option set and a generated foreign key. EF Core only: the other engines have no bulk executor.
///     </para>
/// </remarks>
public class ABulkWriteOfAGeneratedEntityTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task BulkInsert_WritesEveryRow_WithItsKey_AndEveryColumnTheEntityMaps()
    {
        var amenities = new List<Amenity> { NewAmenity("one"), NewAmenity("two"), NewAmenity("three") };

        int written;
        using (var scope = Services.CreateScope())
            written = await BulkAmenities(scope).BulkInsertAsync(amenities, CancellationToken.None);

        written.Should().Be(3);
        foreach (var sent in amenities)
        {
            var read = await ReadAmenityAsync(sent.Id);
            read.Name.Should().Be(sent.Name);
            read.Category.Should().Be(AmenityCategory.Spa);
            read.Keywords.Should().BeEquivalentTo(sent.Keywords);
            read.Support.Email.Should().Be(sent.Support.Email, "the value object's columns are written with the row");
            read.IsDeleted.Should().BeFalse();
        }
    }

    [Fact]
    public async Task BulkUpsert_UpdatesTheRowThatExists_AndInsertsTheOneThatDoesNot()
    {
        var existing = NewAmenity("kept");
        using (var scope = Services.CreateScope())
            await BulkAmenities(scope).BulkInsertAsync([existing], CancellationToken.None);

        existing.SetIconName("changed");
        var fresh = NewAmenity("fresh");
        using (var scope = Services.CreateScope())
            await BulkAmenities(scope).BulkUpsertAsync([existing, fresh], CancellationToken.None);

        (await ReadAmenityAsync(existing.Id)).IconName.Should().Be("changed", "the row with that key was updated");
        (await ReadAmenityAsync(fresh.Id)).Name.Should().Be(fresh.Name, "the row without one was inserted");
    }

    [Fact]
    public async Task BulkInsert_OfAnAuditedTenantRow_StampsTheAudit_AndKeepsItsForeignKey()
    {
        using var tenant = TenantScope.BeginScope("test-tenant");
        var property = Property.Create();
        property.SetCode($"BLK{Guid.NewGuid():N}"[..12]);
        property.SetName("Bulk Property");
        property.SetCity("Rimini");
        property.SetCountry("IT");
        property.SetStarRating(3);
        property.SetIsActive(true); // [VisibleWhen<ActiveOnly>]: an inactive property is not read back
        property.SetCategoryId(SeededCategories.BeachResortId);

        int written;
        using (var scope = Services.CreateScope())
            written = await scope.ServiceProvider.GetRequiredService<Property.Repository>().BulkInsertAsync([property], CancellationToken.None);
        written.Should().Be(1);

        using var read = Services.CreateScope();
        var stored = await read.ServiceProvider.GetRequiredService<IReadRepository<Property>>().GetByIdAsync(property.Id)
                     ?? throw new InvalidOperationException(
                         $"the property {property.Id} is not this tenant's: the bulk insert wrote it without one, or not at all");
        stored.CategoryId.Should().Be(SeededCategories.BeachResortId, "the foreign key the relation generates is a column too");
        stored.CreatedAt.Should().NotBe(default, "the insert stamps the audit columns");
        stored.TenantId.Should().Be("test-tenant");
    }

    private static Amenity NewAmenity(string label)
    {
        var amenity = Amenity.Create(AmenityCategory.Spa);
        amenity.SetName($"Bulk {label} {Guid.NewGuid():N}"[..24]);
        amenity.SetIconName("spa");
        amenity.SetKeywords(["bulk", label]);
        amenity.SetSupport(new ContactInfo($"{label}@example.test", "+39 0541 000000"));
        return amenity;
    }

    private static IBulkRepository<Amenity> BulkAmenities(IServiceScope scope)
        => scope.ServiceProvider.GetRequiredService<IBulkRepository<Amenity>>();

    private async Task<Amenity> ReadAmenityAsync(Guid id)
    {
        using var scope = Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IReadRepository<Amenity>>().GetByIdAsync(id)
               ?? throw new InvalidOperationException($"the bulk write did not leave the amenity {id}");
    }
}
