using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Repository;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog;
using Showcase.Catalog.Entities;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.CrossCutting;

/// <summary>
///     A lookup row retired with <c>[Lookup(Active = nameof(Category.IsActive))]</c>: still read, no longer chosen.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="SeededCategories.RetiredResortId" /> is seeded with <c>IsActive = false</c>. A write that sets a property's category to
///         it is refused with a validation error, on a create and on an update; an active category is written as before.
///     </para>
///     <para>
///         ⚠️ <b>Choosing is not keeping.</b> A property that already holds the retired category stays writable: an update that sends the
///         category back unchanged, or leaves it out, passes and the property keeps it. The check reads the row from the lookup cache and
///         compares with what the property held before the write.
///     </para>
/// </remarks>
public class ARetiredCategoryIsNotChosenTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private async Task<HttpResponseMessage> CreateAsync(Guid categoryId)
        => await PostAsync("/api/properties", new
        {
            code = $"RET{Guid.NewGuid():N}"[..12],
            name = "Retired Category Property",
            city = "Rimini",
            country = "IT",
            starRating = 3,
            categoryId,
        });

    [Fact]
    public async Task AnActiveCategory_IsWritten()
    {
        var response = await CreateAsync(SeededCategories.BeachResortId);

        response.EnsureSuccessStatusCode();
        var created = await ReadJsonAsync(response);
        (await CategoryOfAsync(created.GetProperty("id").GetGuid())).Should().Be(SeededCategories.BeachResortId);
    }

    [Fact]
    public async Task ARetiredCategory_IsRefusedOnACreate()
    {
        var response = await CreateAsync(SeededCategories.RetiredResortId);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync()).Should().Contain("validation.option.inactive");
    }

    [Fact]
    public async Task ARetiredCategory_IsRefusedOnAnUpdate_AndThePropertyKeepsItsCategory()
    {
        var id = (await ReadJsonAsync(await CreateAsync(SeededCategories.BeachResortId))).GetProperty("id").GetGuid();

        var refused = await PutAsync($"/api/properties/{id}", new { id, categoryId = SeededCategories.RetiredResortId });

        refused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await CategoryOfAsync(id)).Should().Be(SeededCategories.BeachResortId, "a refused write leaves nothing behind");
    }

    [Fact]
    public async Task APropertyThatHoldsTheRetiredCategory_StaysWritable()
    {
        var id = (await ReadJsonAsync(await CreateAsync(SeededCategories.BeachResortId))).GetProperty("id").GetGuid();
        await HoldRetiredCategoryAsync(id);

        var sentBack = await PutAsync($"/api/properties/{id}", new { id, name = "Kept", categoryId = SeededCategories.RetiredResortId });
        sentBack.EnsureSuccessStatusCode();
        var leftOut = await PutAsync($"/api/properties/{id}", new { id, name = "Kept again" });
        leftOut.EnsureSuccessStatusCode();

        (await CategoryOfAsync(id)).Should().Be(SeededCategories.RetiredResortId, "the property keeps the category it held");
    }

    /// <summary>
    ///     Gives the property the retired category the way it had it before the category was retired: no write path can now. Through the
    ///     boundary's repository and unit of work, so the same file runs on every engine.
    /// </summary>
    private async Task HoldRetiredCategoryAsync(Guid id)
    {
        using var tenant = TenantScope.BeginScope("test-tenant");
        using var scope = Services.CreateScope();
        var properties = scope.ServiceProvider.GetRequiredService<IRepository<Property>>();
        var property = await properties.GetByIdAsync(id) ?? throw new InvalidOperationException($"no property {id}");

        property.SetCategoryId(SeededCategories.RetiredResortId);
        properties.Update(property);
        await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(typeof(CatalogBoundary)).SaveChangesAsync();
    }

    /// <summary>The category the property holds, read back through the repository rather than from the response the write sent.</summary>
    private async Task<Guid?> CategoryOfAsync(Guid id)
    {
        using var tenant = TenantScope.BeginScope("test-tenant");
        using var scope = Services.CreateScope();
        var property = await scope.ServiceProvider.GetRequiredService<IReadRepository<Property>>().GetByIdAsync(id);
        return (property ?? throw new InvalidOperationException($"no property {id}")).CategoryId;
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }
}
