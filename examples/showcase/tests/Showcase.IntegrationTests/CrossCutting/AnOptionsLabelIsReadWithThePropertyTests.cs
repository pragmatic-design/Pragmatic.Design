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
///     A DTO member marked <c>[OptionLabel]</c> whose label is in a table: the query that reads the property reads, in the caller's
///     language, the label the caller's tenant wrote for its segment (<c>[TenantOptions]</c>) and the title of its category
///     (<c>[Lookup(Label = …)]</c>).
/// </summary>
/// <remarks>
///     The options and the property are written through their endpoints, the category through the boundary's repository (the Showcase has
///     no mutation that writes one), and the labels are read through the query's endpoint: a label reaches the response only if the read
///     itself went to the table.
/// </remarks>
public class AnOptionsLabelIsReadWithThePropertyTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private static string NewKey() => $"seg-{Guid.NewGuid():N}"[..20];

    private static async Task AddOptionAsync(HttpClient client, string key, Dictionary<string, string> label)
    {
        var response = await client.PostAsJsonAsync("/api/catalog/options", new { set = "segment", key, label, order = 1 });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    private async Task<Guid> AddCategoryAsync(LocalizedString title)
    {
        using var scope = Services.CreateScope();
        var category = Category.Create();
        category.SetName($"Labelled {Guid.NewGuid():N}"[..20]);
        category.SetTitle(title);
        scope.ServiceProvider.GetRequiredService<IRepository<Category>>().Add(category);
        await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(typeof(CatalogBoundary)).SaveChangesAsync();
        return category.PersistenceId;
    }

    private async Task<string> CreatePropertyAsync(string? segment = null, Guid? categoryId = null)
    {
        var code = $"SGL{Guid.NewGuid():N}"[..12];
        var response = await PostAsync("/api/properties", new { code, name = "Labelled Property", city = "Rimini", country = "IT", starRating = 3, segment, categoryId });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return code;
    }

    private async Task<JsonElement> ReadAsync(string code, string culture)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/properties/labels?code={code}");
        request.Headers.Add("Accept-Language", culture);
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var items = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("items");
        items.GetArrayLength().Should().Be(1);
        return items[0].Clone();
    }

    /// <summary>The member's value; null when the response leaves it out, as it does a null member.</summary>
    private static string? Label(JsonElement read, string member)
        => read.TryGetProperty(member, out var label) && label.ValueKind != JsonValueKind.Null ? label.GetString() : null;

    [Fact]
    public async Task TheSegmentsLabel_IsTheTenantsOwn_InTheCallersLanguage()
    {
        var key = NewKey();
        await AddOptionAsync(Client, key, new() { ["en"] = "Luxury", ["it"] = "Lusso" });
        await AddOptionAsync(CreateClientAs("other-tenant-user", tenantId: "other-tenant"), key, new() { ["en"] = "Budget", ["it"] = "Economico" });
        var code = await CreatePropertyAsync(segment: key);

        var english = await ReadAsync(code, "en");
        var italian = await ReadAsync(code, "it");

        english.GetProperty("segment").GetString().Should().Be(key);
        Label(english, "segmentLabel").Should().Be("Luxury", "the label the caller's tenant wrote, not the other tenant's");
        Label(italian, "segmentLabel").Should().Be("Lusso");
    }

    [Fact]
    public async Task TheCategorysLabel_IsItsTitle_InTheCallersLanguage()
    {
        var category = await AddCategoryAsync(LocalizedString.From(("en", "Glamping"), ("it", "Campeggio di lusso")));
        var code = await CreatePropertyAsync(categoryId: category);

        var english = await ReadAsync(code, "en");
        var italian = await ReadAsync(code, "it");

        english.GetProperty("categoryId").GetGuid().Should().Be(category);
        Label(english, "categoryLabel").Should().Be("Glamping");
        Label(italian, "categoryLabel").Should().Be("Campeggio di lusso");
    }

    [Fact]
    public async Task APropertyFiledUnderNothing_HasNoLabels()
    {
        var code = await CreatePropertyAsync();

        var read = await ReadAsync(code, "en");

        read.GetProperty("code").GetString().Should().Be(code, "the row itself was read");
        Label(read, "segmentLabel").Should().BeNull();
        Label(read, "categoryLabel").Should().BeNull();
    }
}
