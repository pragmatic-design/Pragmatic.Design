using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.CrossCutting;

/// <summary>
///     A content language next to the interface language (#1141): an English interface over Italian content. What the application ships — an
///     error's detail — is English; what the database holds — a description — is Italian, read and written in Italian. The sort is
///     <c>AGridSortedInTheContentLanguageTests</c>, which the documents engine leaves out.
/// </summary>
/// <remarks>
///     The interface comes from <c>Accept-Language</c>, the content from <c>X-Content-Language</c>. Both cultures are the host's supported
///     ones (<c>en-US</c>, <c>it-IT</c>), so either header names a culture the request can hold.
/// </remarks>
public class AContentLanguageNextToTheInterfaceLanguageTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private static HttpRequestMessage EnglishOverItalian(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("Accept-Language", "en-US");
        request.Headers.Add("X-Content-Language", "it-IT");
        return request;
    }

    private async Task<Guid> APropertyDescribedAsync(object description)
    {
        var created = await PostAsync<JsonElement>("/api/properties", new
        {
            code = $"CL{Guid.NewGuid():N}"[..12],
            name = "Content Language Property",
            city = "Rimini",
            country = "IT",
            starRating = 4,
            description,
        });

        return created.GetProperty("id").GetGuid();
    }

    private async Task<JsonElement> ReadAsync(Guid id)
    {
        using var request = EnglishOverItalian(HttpMethod.Get, $"/api/properties/{id}");
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
    }

    [Fact]
    public async Task AnEnglishInterfaceOverItalianContent_ReadsTheNamesInItalian_AndTheMessagesInEnglish()
    {
        var id = await APropertyDescribedAsync(new Dictionary<string, string> { ["en-US"] = "A quiet hotel", ["it-IT"] = "Un albergo tranquillo" });

        var read = await ReadAsync(id);

        read.GetProperty("description").GetString().Should().Be("Un albergo tranquillo", "a description is content");

        // The typed RoomUnavailableError (409): its title and detail are translations the application ships.
        var property = await PostAsync<JsonElement>("/api/properties", new
        {
            code = $"CLR-{Guid.NewGuid():N}"[..12], name = $"CLRProp-{Guid.NewGuid():N}"[..20], city = "Rome", country = "IT", starRating = 3,
        });
        var guest = await PostAsync<JsonElement>("/api/guests", new { firstName = "Content", lastName = "Guest", email = $"content.{Guid.NewGuid():N}@test.com" });
        var roomType = await PostAsync<JsonElement>("/api/room-types", new
        {
            propertyId = property.GetProperty("id").GetGuid(), name = "CL Room", code = "CLR", baseRate = 100m, totalRooms = 5,
        });
        using var reservation = EnglishOverItalian(HttpMethod.Post, "/api/reservations?api-version=1.0");
        reservation.Content = JsonContent.Create(new
        {
            request = new
            {
                guestId = guest.GetProperty("id").GetGuid(),
                propertyId = property.GetProperty("id").GetGuid(),
                roomTypeId = roomType.GetProperty("id").GetGuid(),
                checkIn = DateTimeOffset.UtcNow.AddDays(30).ToString("O"),
                checkOut = DateTimeOffset.UtcNow.AddDays(33).ToString("O"),
                numberOfGuests = 5,
            },
        });
        var refused = await Client.SendAsync(reservation);

        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        problem.GetProperty("detail").GetString().Should().Be("The requested room is not available for the selected dates", "a message is the interface's");
    }

    /// <summary>
    ///     A single text written under an Italian content language sets the Italian description and keeps the English one; an object of
    ///     translations still replaces them all.
    /// </summary>
    [Fact]
    public async Task ASingleTextWrittenInTheContentLanguage_KeepsTheOtherTranslations()
    {
        var id = await APropertyDescribedAsync(new Dictionary<string, string> { ["en-US"] = "On the hill" });

        using (var update = EnglishOverItalian(HttpMethod.Put, $"/api/properties/{id}"))
        {
            update.Content = JsonContent.Create(new { id, description = "Sulla collina" });
            var written = await Client.SendAsync(update);
            written.IsSuccessStatusCode.Should().BeTrue(await written.Content.ReadAsStringAsync());
        }

        var all = (await ReadAsync(id)).GetProperty("descriptions");
        all.GetProperty("it-IT").GetString().Should().Be("Sulla collina");
        all.GetProperty("en-US").GetString().Should().Be("On the hill", "a single text writes one translation, not all of them");

        using (var replace = EnglishOverItalian(HttpMethod.Put, $"/api/properties/{id}"))
        {
            replace.Content = JsonContent.Create(new { id, description = new Dictionary<string, string> { ["it-IT"] = "Al mare" } });
            (await Client.SendAsync(replace)).IsSuccessStatusCode.Should().BeTrue();
        }

        var replaced = (await ReadAsync(id)).GetProperty("descriptions");
        replaced.GetProperty("it-IT").GetString().Should().Be("Al mare");
        replaced.TryGetProperty("en-US", out _).Should().BeFalse("an object of translations is the whole value");
    }
}
