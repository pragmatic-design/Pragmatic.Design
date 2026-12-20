using System.Net;
using System.Text.Json;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog.Dtos;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.CrossCutting;

/// <summary>
///     A localized field read through the projection a DTO declares (<see cref="PropertyDescriptionDto" />), on every engine.
/// </summary>
/// <remarks>
///     The column is JSON: EF Core reads it through its value converter, the engines through their own query model. The projection reads
///     the text in the caller's content language (#1141) after the column is read, and carries every translation beside it. The rest of the
///     localized field's round trip is <see cref="LocalizedFieldTests" />.
/// </remarks>
public class LocalizedFieldProjectionTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private async Task<string> APropertyDescribedAsync(object description)
    {
        var code = $"LOC{Guid.NewGuid():N}"[..12];
        await PostAsync<JsonElement>("/api/properties", new
        {
            code,
            name = "Localized Property",
            city = "Rimini",
            country = "IT",
            starRating = 4,
            description,
        });

        return code;
    }

    private async Task<JsonElement> ReadAsync(string code, string? content)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/properties/descriptions?code={code}");
        request.Headers.Add("Accept-Language", "en-US");
        if (content is not null)
            request.Headers.Add("X-Content-Language", content);
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var items = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("items");
        items.GetArrayLength().Should().Be(1);
        return items[0].Clone();
    }

    [Fact]
    public async Task TheProjection_CarriesTheLocalizedField_InTheContentLanguage_AndEveryTranslation()
    {
        var code = await APropertyDescribedAsync(new Dictionary<string, string> { ["en-US"] = "By the sea", ["it-IT"] = "Sul mare" });

        var italian = await ReadAsync(code, "it-IT");
        var english = await ReadAsync(code, content: null);

        italian.GetProperty("description").GetString().Should().Be("Sul mare", "the text is read in the content language");
        english.GetProperty("description").GetString().Should().Be("By the sea", "with none named, the content language is the interface's");
        var all = italian.GetProperty("descriptions");
        all.GetProperty("en-US").GetString().Should().Be("By the sea");
        all.GetProperty("it-IT").GetString().Should().Be("Sul mare");
    }

    /// <summary>A description with no translation in the content language reads the next language of the chain, as the response shows it.</summary>
    [Fact]
    public async Task TheProjection_FallsBack_WhenTheContentLanguageHasNoTranslation()
    {
        var code = await APropertyDescribedAsync(new Dictionary<string, string> { ["en-US"] = "On the hill" });

        (await ReadAsync(code, "it-IT")).GetProperty("description").GetString().Should().Be("On the hill");
    }
}
