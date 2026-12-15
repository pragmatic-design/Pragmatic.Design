using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Persistence.Repository;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog.Entities;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.DomainActions;

/// <summary>
///     An operation creates or updates a row by its domain key, through the contract it injects (#1169).
/// </summary>
/// <remarks>
///     <para>
///         <c>UpsertAmenityByNameAction</c> holds an <c>IBulkRepository&lt;Amenity&gt;</c> and calls
///         <c>UpsertByLogicKeyAsync</c>. The first call inserts, the second finds the row by <c>Name</c> and updates it: one row
///         carries the name, under the key it got the first time.
///     </para>
///     <para>
///         Shared by the three engines' suites. EF Core writes it as one statement on the key's columns, the Sql and documents
///         engines as a read by the key followed by the write; the result has to be the same.
///     </para>
/// </remarks>
public class AnActionUpsertsByTheDomainKeyTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task AnAction_UpsertsByTheDomainKey_InsertingFirst_ThenUpdatingTheSameRow()
    {
        var name = $"Upsert-{Guid.NewGuid():N}"[..20];

        await UpsertAsync(name, "pool");
        var inserted = await GetAsync<JsonElement>($"/api/amenities/by-name/{name}");
        await UpsertAsync(name, "spa");
        var updated = await GetAsync<JsonElement>($"/api/amenities/by-name/{name}");

        updated.GetProperty("id").GetGuid().Should().Be(inserted.GetProperty("id").GetGuid(),
            "the second call found the row by its domain key and kept its key");
        updated.GetProperty("iconName").GetString().Should().Be("spa", "the second call updated the row");
        (await CountNamedAsync(name)).Should().Be(1, "one row carries the name, not one per call");
    }

    /// <summary>The control: another name is another row.</summary>
    /// <remarks>
    ///     Without it, "one row carries the name" holds for an upsert that matches whatever row it finds first, or none at all and
    ///     updates nothing.
    /// </remarks>
    [Fact]
    public async Task AnotherName_IsAnotherRow()
    {
        var first = $"Upsert-{Guid.NewGuid():N}"[..20];
        var second = $"Upsert-{Guid.NewGuid():N}"[..20];

        await UpsertAsync(first, "pool");
        await UpsertAsync(second, "spa");

        (await GetAsync<JsonElement>($"/api/amenities/by-name/{first}")).GetProperty("iconName").GetString().Should().Be("pool");
        (await GetAsync<JsonElement>($"/api/amenities/by-name/{second}")).GetProperty("iconName").GetString().Should().Be("spa");
    }

    private async Task UpsertAsync(string name, string iconName)
    {
        var response = await PutAsync($"/api/amenities/by-name/{name}", new { iconName });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    /// <summary>The rows with this name, read through the specification the domain key declares.</summary>
    private async Task<int> CountNamedAsync(string name)
    {
        using var scope = Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IReadRepository<Amenity>>().CountAsync(AmenitySpecifications.ByName(name));
    }
}
