using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Pragmatic.Internationalization.Types;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Repository;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog;
using Showcase.Catalog.Entities;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.CrossCutting;

/// <summary>
///     <c>[HasDisplayName("@Code @Name")]</c> on <see cref="Property" /> (#1136): the database composes the name at every save from the tenant's
///     pattern, or the attribute's in the host's default language, and writes it again when a table a token reads changes.
/// </summary>
/// <remarks>
///     <para>
///         Each test writes its patterns under a tenant of its own: a pattern is the tenant's, and the type's pattern names every property the
///         tenant has.
///     </para>
///     <para>The names are read back through the repository, from the row, not from a response the write sent.</para>
/// </remarks>
public class APropertysDisplayNameIsComposedTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private const string Route = "/api/catalog/display-names/Property";

    [Fact]
    public async Task AProperty_IsNamedByTheAttributesPattern_InTheDefaultLanguage()
    {
        var client = NewTenant(out var tenant);
        var code = NewCode();

        var id = await CreateAsync(client, code, "Harbour View");

        (await NameOfAsync(tenant, id))["en"].Should().Be($"{code} Harbour View");
    }

    [Fact]
    public async Task ATenantsPattern_NamesItsProperties_InTheLanguageItIsWrittenIn()
    {
        var client = NewTenant(out var tenant);
        await SetPatternAsync(client, "it", "@Name (@Code)");
        var code = NewCode();

        var id = await CreateAsync(client, code, "Vista Porto");

        var name = await NameOfAsync(tenant, id);
        name["it"].Should().Be($"Vista Porto ({code})");
        name.ContainsKey("en").Should().BeFalse("the tenant's patterns replace the attribute's, which names only a tenant that wrote none");
    }

    [Fact]
    public async Task APatternThatDoesNotParse_OrNamesAnUnknownToken_IsRefused()
    {
        var client = NewTenant(out _);

        (await PutPatternAsync(client, "it", "@")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await PutPatternAsync(client, "it", "@Nickname")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await PutPatternAsync(client, "it", "@RoomTypes.Name")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity,
            "a child's member is not a token: only its count is");
    }

    // The codes and the names are chosen so that the two orders disagree: by the English name ("@Code @Name") A before B, by the Italian one
    // ("@Name") B before A. A sort by the stored JSON, or by the name in the wrong language, gives a wrong order.

    [Fact]
    public async Task ASortByName_OrdersByTheNameInTheCallersLanguage_ThenByTheFallbacks()
    {
        var client = NewTenant(out _);
        await SetPatternAsync(client, "en", "@Code @Name");
        await SetPatternAsync(client, "it", "@Name");
        var prefix = NewCode();
        await CreateAsync(client, prefix + "A", "Zefiro");
        await CreateAsync(client, prefix + "B", "Alba");

        (await CodesByNameAsync(client, prefix, "it-IT")).Should().Equal(prefix + "B", prefix + "A");
        (await CodesByNameAsync(client, prefix, "en-US")).Should().Equal(prefix + "A", prefix + "B");
        (await CodesByNameAsync(client, prefix, "de-DE")).Should().Equal([prefix + "A", prefix + "B"],
            "no pattern is written in German: the sort reads the English name, the last of the fallbacks");
    }

    /// <summary>
    ///     The category's title is renamed by a statement the application never sees: the trigger on the category's table writes the name of every
    ///     property that reads it.
    /// </summary>
    [Fact]
    public async Task RenamingTheCategory_OutsideTheApplication_RenamesItsProperties()
    {
        var client = NewTenant(out var tenant);
        await SetPatternAsync(client, "en", "@Category.Title (@Code)");
        var category = await AddCategoryAsync(LocalizedString.From(("en", "Glamping")));
        var code = NewCode();
        var id = await CreateAsync(client, code, "Under Canvas", category);
        (await NameOfAsync(tenant, id))["en"].Should().Be($"Glamping ({code})");

        await using (var connection = new NpgsqlConnection(Fixture.AppConnectionString))
        {
            await connection.OpenAsync();
            await using var rename = new NpgsqlCommand("""UPDATE "Categories" SET "Title" = '{"en":"Yurts"}' WHERE "PersistenceId" = @id""", connection);
            rename.Parameters.AddWithValue("id", category);
            (await rename.ExecuteNonQueryAsync()).Should().Be(1);
        }

        (await NameOfAsync(tenant, id))["en"].Should().Be($"Yurts ({code})");
    }

    private HttpClient NewTenant(out string tenant)
    {
        tenant = $"dn-{Guid.NewGuid():N}"[..16];
        return CreateClientAs("display-names-user", tenantId: tenant);
    }

    private static string NewCode() => $"DN{Guid.NewGuid():N}"[..10].ToUpperInvariant();

    private static Task<HttpResponseMessage> PutPatternAsync(HttpClient client, string language, string pattern)
        => client.PutAsJsonAsync(Route, new { language, pattern });

    private static async Task SetPatternAsync(HttpClient client, string language, string pattern)
    {
        var response = await PutPatternAsync(client, language, pattern);
        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());
    }

    private static async Task<Guid> CreateAsync(HttpClient client, string code, string name, Guid? categoryId = null)
    {
        var response = await client.PostAsJsonAsync("/api/properties", new { code, name, city = "Rimini", country = "IT", starRating = 3, categoryId });
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.Created, body);
        return JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid();
    }

    private async Task<Guid> AddCategoryAsync(LocalizedString title)
    {
        using var scope = Services.CreateScope();
        var category = Category.Create();
        category.SetName($"Named {Guid.NewGuid():N}"[..20]);
        category.SetTitle(title);
        scope.ServiceProvider.GetRequiredService<IRepository<Category>>().Add(category);
        await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(typeof(CatalogBoundary)).SaveChangesAsync();
        return category.PersistenceId;
    }

    /// <summary>The codes of the tenant's properties starting with <paramref name="prefix" />, sorted by name for a caller in <paramref name="culture" />.</summary>
    private static async Task<List<string>> CodesByNameAsync(HttpClient client, string prefix, string culture)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/properties/names?code={prefix}&nameSort=Ascending");
        request.Headers.Add("Accept-Language", culture);
        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body).RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("code").GetString()!).ToList();
    }

    /// <summary>The name the row holds, read through the repository under the tenant.</summary>
    private async Task<IReadOnlyDictionary<string, string>> NameOfAsync(string tenant, Guid id)
    {
        using var scope = TenantScope.BeginScope(tenant);
        using var services = Services.CreateScope();
        var property = await services.ServiceProvider.GetRequiredService<IReadRepository<Property>>().GetByIdAsync(id);
        return (property ?? throw new InvalidOperationException($"no property {id}")).DisplayName;
    }
}
