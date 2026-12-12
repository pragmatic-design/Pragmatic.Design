using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.CrossCutting;

/// <summary>
///     A DTO member marked <c>[OptionLabel("Segment")]</c> over a <c>[TenantOptions]</c> member: the query that reads the property reads the
///     label the caller's tenant wrote for its segment, in the caller's language.
/// </summary>
/// <remarks>
///     The options and the property are written through their endpoints, and the label is read through the query's: the label reaches the
///     response only if the read itself went to the option table.
/// </remarks>
public class ASegmentsLabelIsReadWithThePropertyTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private static string NewKey() => $"seg-{Guid.NewGuid():N}"[..20];

    private static async Task AddOptionAsync(HttpClient client, string key, Dictionary<string, string> label)
    {
        var response = await client.PostAsJsonAsync("/api/catalog/options", new { set = "segment", key, label, order = 1 });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    private async Task<string> CreatePropertyAsync(string? segment)
    {
        var code = $"SGL{Guid.NewGuid():N}"[..12];
        var response = await PostAsync("/api/properties", new { code, name = "Labelled Property", city = "Rimini", country = "IT", starRating = 3, segment });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return code;
    }

    private async Task<JsonElement> ReadAsync(string code, string culture)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/properties/segments?code={code}");
        request.Headers.Add("Accept-Language", culture);
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var items = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("items");
        items.GetArrayLength().Should().Be(1);
        return items[0].Clone();
    }

    [Fact]
    public async Task TheLabel_IsTheTenantsOwn_InTheCallersLanguage()
    {
        var key = NewKey();
        await AddOptionAsync(Client, key, new() { ["en"] = "Luxury", ["it"] = "Lusso" });
        await AddOptionAsync(CreateClientAs("other-tenant-user", tenantId: "other-tenant"), key, new() { ["en"] = "Budget", ["it"] = "Economico" });
        var code = await CreatePropertyAsync(key);

        var english = await ReadAsync(code, "en");
        var italian = await ReadAsync(code, "it");

        english.GetProperty("segment").GetString().Should().Be(key);
        english.GetProperty("segmentLabel").GetString().Should().Be("Luxury", "the label the caller's tenant wrote, not the other tenant's");
        italian.GetProperty("segmentLabel").GetString().Should().Be("Lusso");
    }

    [Fact]
    public async Task APropertyWithoutASegment_HasNoLabel()
    {
        var code = await CreatePropertyAsync(null);

        var read = await ReadAsync(code, "en");

        // The response leaves a null member out.
        (read.TryGetProperty("segmentLabel", out var label) ? label.ValueKind : JsonValueKind.Null).Should().Be(JsonValueKind.Null);
        read.TryGetProperty("code", out _).Should().BeTrue("the row itself was read");
    }
}
