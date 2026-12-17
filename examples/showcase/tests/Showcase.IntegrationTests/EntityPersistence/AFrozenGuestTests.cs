using System.Net;
using System.Text.Json;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.EntityPersistence;

/// <summary>
///     <c>[Freezable]</c> on <c>Guest</c> (#1139): a frozen guest refuses a comment, a child its <c>[HasComments]</c> generates, and nobody
///     writes it past the freeze, because Booking keeps no audit trail for the bypass to be recorded in.
/// </summary>
/// <remarks>
///     The default client holds <c>booking.*</c>, and with it <c>booking.guest.write-frozen</c>: what refuses its write is the missing
///     trail, not a missing permission.
/// </remarks>
public class AFrozenGuestTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task ACommentOnAFrozenGuest_IsRefused()
    {
        var guestId = await AGuestAsync();
        (await AddCommentAsync(guestId, "Before the freeze.")).IsSuccessStatusCode.Should().BeTrue("the control: an unfrozen guest takes comments");
        (await PostAsync($"/api/booking/guests/{guestId}/freeze", new { })).StatusCode.Should().Be(HttpStatusCode.OK);

        await RefusedAsync(await AddCommentAsync(guestId, "After the freeze."));
    }

    [Fact]
    public async Task TheWriteFrozenPermission_WithoutATrail_WritesNothing()
    {
        var guestId = await AGuestAsync();
        (await PostAsync($"/api/booking/guests/{guestId}/freeze", new { })).StatusCode.Should().Be(HttpStatusCode.OK);

        await RefusedAsync(await PutAsync($"/api/guests/{guestId}", new { id = guestId, phone = "+39 055 000000" }));
    }

    /// <summary>The control: the same write on the unfrozen guest goes through.</summary>
    [Fact]
    public async Task TheSameWriteOnAnUnfrozenGuest_GoesThrough()
    {
        var guestId = await AGuestAsync();
        (await PostAsync($"/api/booking/guests/{guestId}/freeze", new { })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PostAsync($"/api/booking/guests/{guestId}/unfreeze", new { })).StatusCode.Should().Be(HttpStatusCode.OK);

        var put = await PutAsync($"/api/guests/{guestId}", new { id = guestId, phone = "+39 055 000000" });
        put.IsSuccessStatusCode.Should().BeTrue(await put.Content.ReadAsStringAsync());
        (await AddCommentAsync(guestId, "After the unfreeze.")).IsSuccessStatusCode.Should().BeTrue();
    }

    private async Task<Guid> AGuestAsync()
    {
        var guest = await PostAsync<JsonElement>("/api/guests", new { firstName = "Frozen", lastName = "Guest", email = $"frz.{Guid.NewGuid():N}@test.com" });
        return guest.GetProperty("id").GetGuid();
    }

    private Task<HttpResponseMessage> AddCommentAsync(Guid guestId, string content)
        => PostAsync($"/api/booking/guests/{guestId}/comments", new { content });

    private static async Task RefusedAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.Conflict, body);
        using var problem = JsonDocument.Parse(body);
        problem.RootElement.GetProperty("code").GetString().Should().Be("RECORD_FROZEN");
    }
}
