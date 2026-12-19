using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Internationalization.Types;
using Pragmatic.Persistence.Repository;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog;
using Showcase.Catalog.Entities;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.CrossCutting;

/// <summary>
///     A grid sorted by a translated name, under an English interface over Italian content (#1141): the order is the content language's, in
///     the statement, with the fallback for a row the content language has no translation for.
/// </summary>
/// <remarks>
///     The name is a category's title (<c>[Lookup(Label = …)]</c>), sorted through <c>GET /api/properties/labels</c>: stored content, so
///     the content language orders it, not the interface's.
/// </remarks>
public class AGridSortedInTheContentLanguageTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    /// <summary>
    ///     The three orders disagree — by English, by Italian alone (the untranslated row a null), by Italian with the fallback — so a sort in
    ///     any other language, or one that drops the fallback, gives a wrong order.
    /// </summary>
    [Fact]
    public async Task AGridSortedByATranslatedName_IsInTheContentLanguagesOrder_WithTheFallback()
    {
        var prefix = $"CLS{Guid.NewGuid():N}"[..10];
        var a = await AddCategoryAsync(LocalizedString.From(("en-US", "Zenith"), ("it-IT", "Alba")));
        var b = await AddCategoryAsync(LocalizedString.From(("en-US", "Aurora"), ("it-IT", "Zefiro")));
        var c = await AddCategoryAsync(LocalizedString.From(("en-US", "Middle")));
        await AddPropertyAsync(prefix + "A", a);
        await AddPropertyAsync(prefix + "B", b);
        await AddPropertyAsync(prefix + "C", c);

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/properties/labels?code={prefix}&categoryLabelSort=0");
        request.Headers.Add("Accept-Language", "en-US");
        request.Headers.Add("X-Content-Language", "it-IT");
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var items = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("items");

        items.EnumerateArray().Select(i => i.GetProperty("code").GetString()).Should().Equal(prefix + "A", prefix + "C", prefix + "B");
        items.EnumerateArray().Select(i => i.GetProperty("categoryLabel").GetString()).Should().Equal("Alba", "Middle", "Zefiro");
    }

    private async Task AddPropertyAsync(string code, Guid categoryId)
    {
        var response = await Client.PostAsJsonAsync("/api/properties", new { code, name = "Sorted Property", city = "Rimini", country = "IT", starRating = 3, categoryId });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    private async Task<Guid> AddCategoryAsync(LocalizedString title)
    {
        using var scope = Services.CreateScope();
        var category = Category.Create();
        category.SetName($"Content {Guid.NewGuid():N}"[..20]);
        category.SetTitle(title);
        scope.ServiceProvider.GetRequiredService<IRepository<Category>>().Add(category);
        await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(typeof(CatalogBoundary)).SaveChangesAsync();
        return category.PersistenceId;
    }
}
