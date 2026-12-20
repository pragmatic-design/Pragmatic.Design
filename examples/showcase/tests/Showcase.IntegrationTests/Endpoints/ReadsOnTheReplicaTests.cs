using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Persistence.Connections;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Endpoints;

/// <summary>
///     The App database with a read connection (#1146): <c>ConnectionStrings:App:Read</c> points at a second database that nothing copies the
///     primary into, so what a read answers says where it went. A declared query and a read endpoint read there; a mutation reads and writes the
///     primary.
/// </summary>
/// <remarks>
///     <para>
///         Two more hosts put rows where each test needs them, through the API and on any engine: one whose App database is the replica (what it
///         writes is on the replica only), one with no read connection (it reads the primary, as every host did before).
///     </para>
///     <para>
///         The window after a write is off in this class's host (<see cref="ReadYourWritesOptions.Window" /> zero): with it, every read right
///         after a test's own write would go to the primary, which is <see cref="ReadYourWritesTests" />' subject.
///     </para>
/// </remarks>
public class ReadsOnTheReplicaTests(PostgresFixture fixture) : IntegrationTestBase(fixture), IAsyncLifetime
{
    private ShowcaseWebFactory? _replicaHost;
    private ShowcaseWebFactory? _primaryHost;

    protected override bool NeedsItsOwnHost => true;

    protected override IReadOnlyDictionary<string, string?>? OwnHostSettings => new Dictionary<string, string?>
    {
        ["ConnectionStrings:App:Read"] = Fixture.ReplicaConnectionString,
    };

    protected override Action<IServiceCollection>? OwnHostServices
        => services => services.AddSingleton(new ReadYourWritesOptions { Window = TimeSpan.Zero });

    /// <summary>A client of the host whose App database is the replica: a row it writes is on the replica and nowhere else.</summary>
    private HttpClient OnTheReplica => Like(_replicaHost ??= new ShowcaseWebFactory(Fixture, new Dictionary<string, string?>
    {
        ["ConnectionStrings:App"] = Fixture.ReplicaConnectionString,
    }));

    /// <summary>A client of a host with no read connection: it reads the primary.</summary>
    private HttpClient OnThePrimary => Like(_primaryHost ??= new ShowcaseWebFactory(Fixture));

    async Task IAsyncLifetime.DisposeAsync()
    {
        if (_replicaHost is not null)
            await _replicaHost.DisposeAsync();
        if (_primaryHost is not null)
            await _primaryHost.DisposeAsync();
        await DisposeAsync();
    }

    [Fact]
    public async Task AReadEndpoint_ReadsTheReplica_NotThePrimary()
    {
        var onPrimary = await AddPropertyAsync(Client, "Primary stay");
        var onReplica = await AddPropertyAsync(OnTheReplica, "Replica stay");

        (await Client.GetAsync($"/api/properties/{onPrimary}")).StatusCode
            .Should().Be(HttpStatusCode.NotFound, "the row is on the primary only, and the read went to the replica");

        var found = await Client.GetAsync($"/api/properties/{onReplica}");
        found.StatusCode.Should().Be(HttpStatusCode.OK, await found.Content.ReadAsStringAsync());
        (await found.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("name").GetString().Should().Be("Replica stay");
    }

    [Fact]
    public async Task ADeclaredQuery_ReadsTheReplica_NotThePrimary()
    {
        var onPrimary = Code();
        var onReplica = Code();
        await AddPropertyAsync(Client, "Primary stay", onPrimary);
        await AddPropertyAsync(OnTheReplica, "Replica stay", onReplica);

        (await ItemsAsync(Client, $"/api/properties/descriptions?Code={onPrimary}")).Should().BeEmpty("the row is on the primary only, and the query went to the replica");
        (await ItemsAsync(Client, $"/api/properties/descriptions?Code={onReplica}")).Should().ContainSingle();
    }

    [Fact]
    public async Task AQueryDeclaredReadFromPrimary_ReadsThePrimary()
    {
        var code = Code();
        await AddPropertyAsync(Client, "Primary stay", code);

        (await ItemsAsync(Client, $"/api/properties/descriptions?Code={code}")).Should().BeEmpty("the control: a query that did not ask reads the replica");
        (await ItemsAsync(Client, $"/api/properties/codes?Code={code}")).Should().ContainSingle("the query reads the primary, which has the row the replica lacks");
    }

    [Fact]
    public async Task AMutation_ReadsAndWritesThePrimary()
    {
        var id = await AddPropertyAsync(Client, "Primary stay");

        // The update loads the row first: on the replica it would not be found.
        var updated = await Client.PutAsJsonAsync($"/api/properties/{id}", new { id, starRating = 5 }, JsonOptions);
        updated.StatusCode.Should().Be(HttpStatusCode.NoContent, await updated.Content.ReadAsStringAsync());

        var onPrimary = await OnThePrimary.GetAsync($"/api/properties/{id}");
        onPrimary.StatusCode.Should().Be(HttpStatusCode.OK, await onPrimary.Content.ReadAsStringAsync());
        (await onPrimary.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("starRating").GetInt32().Should().Be(5);
        (await OnTheReplica.GetAsync($"/api/properties/{id}")).StatusCode
            .Should().Be(HttpStatusCode.NotFound, "nothing a write does reaches the replica here");
    }

    /// <summary>A client of <paramref name="host" /> that is the same caller as <see cref="IntegrationTestBase.Client" />: same tenant, user, permissions.</summary>
    private HttpClient Like(ShowcaseWebFactory host)
    {
        var client = host.CreateClient();
        foreach (var header in Client.DefaultRequestHeaders)
            client.DefaultRequestHeaders.Add(header.Key, header.Value);
        return client;
    }

    private static async Task<List<JsonElement>> ItemsAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("items").EnumerateArray().ToList();
    }

    private static string Code() => $"RR{Guid.NewGuid():N}"[..12];

    internal static async Task<Guid> AddPropertyAsync(HttpClient client, string name, string? code = null)
    {
        var response = await client.PostAsJsonAsync("/api/properties", new { code = code ?? Code(), name, city = "Rimini", country = "IT", starRating = 3 }, JsonOptions);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("id").GetGuid();
    }
}
