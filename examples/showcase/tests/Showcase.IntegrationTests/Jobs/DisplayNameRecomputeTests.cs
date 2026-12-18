using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Jobs;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.DisplayNames;
using Pragmatic.Persistence.Repository;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog;
using Showcase.Catalog.Entities;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Jobs;

/// <summary>
///     A pattern written for a tenant renames the properties it already has: the set action queues the catalogue's recompute job, which writes
///     every name again in the database, in batches of the key's order, without reading a property into the application.
/// </summary>
/// <remarks>
///     The host is this class's own, with the catalogue's display name database wrapped by one that records each statement it is handed: the
///     recompute reaches the database through it alone, so the record is what the job sent.
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
[Trait("Category", "Integration")]
public sealed class DisplayNameRecomputeTests(PostgresFixture fixture) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ConcurrentQueue<(string Kind, string Sql)> _sent = new();
    private readonly string _tenant = $"dn-{Guid.NewGuid():N}"[..16];
    private ShowcaseWebFactory _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new ShowcaseWebFactory(fixture, extraServices: Record);
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Tenant-Id", _tenant);
        _client.DefaultRequestHeaders.Add("X-User-Id", "display-names-user");
        _client.DefaultRequestHeaders.Add("X-User-Name", "Display Names User");
        _client.DefaultRequestHeaders.Add("X-User-Permissions", "catalog.*");
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync().ConfigureAwait(false);
    }

    [Fact]
    public async Task APatternChange_RenamesTheTenantsProperties_WithoutReadingOne()
    {
        var first = await CreateAsync("Ponente");
        var second = await CreateAsync("Levante");
        (await NameOfAsync(first.Id)).ContainsKey("it").Should().BeFalse("no Italian pattern yet");

        var set = await _client.PutAsJsonAsync("/api/catalog/display-names/Property", new { language = "it", pattern = "Casa @Name" }, Json);
        set.StatusCode.Should().Be(HttpStatusCode.NoContent, await set.Content.ReadAsStringAsync());
        _sent.Clear();
        await RunTheRecomputeAsync();

        (await NameOfAsync(first.Id))["it"].Should().Be("Casa Ponente");
        (await NameOfAsync(second.Id))["it"].Should().Be("Casa Levante");
        _sent.Should().NotBeEmpty();
        _sent.Where(s => s.Kind == "execute").Should().NotBeEmpty();
        _sent.Where(s => s.Kind == "execute").Should().OnlyContain(s => s.Sql.TrimStart().StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase),
            "each batch is one UPDATE the database composes the names in");
        _sent.Where(s => s.Kind == "key").Should().OnlyContain(s => s.Sql.Contains("\"Value\"", StringComparison.Ordinal),
            "what is read back is the key that ends a batch, never a row");
    }

    private async Task RunTheRecomputeAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var job = scope.ServiceProvider.GetRequiredService<RecomputeCatalogDisplayNamesJob>();
        await job.ExecuteAsync(
            new JobContext(Guid.NewGuid(), typeof(RecomputeCatalogDisplayNamesJob).FullName!, DateTimeOffset.UtcNow, Attempt: 0, MaxAttempts: 1),
            CancellationToken.None);
    }

    private async Task<(Guid Id, string Code)> CreateAsync(string name)
    {
        var code = $"RC{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        var response = await _client.PostAsJsonAsync("/api/properties", new { code, name, city = "Genova", country = "IT", starRating = 3 }, Json);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.Created, body);
        return (JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid(), code);
    }

    private async Task<IReadOnlyDictionary<string, string>> NameOfAsync(Guid id)
    {
        using var tenant = TenantScope.BeginScope(_tenant);
        using var scope = _factory.Services.CreateScope();
        var property = await scope.ServiceProvider.GetRequiredService<IReadRepository<Property>>().GetByIdAsync(id);
        return (property ?? throw new InvalidOperationException($"no property {id}")).DisplayName;
    }

    /// <summary>Wraps the catalogue's display name database, whichever engine registered it, in <see cref="RecordingDatabase" />.</summary>
    private void Record(IServiceCollection services)
    {
        var registered = services.Single(d => d.ServiceType == typeof(IDisplayNameDatabase) && Equals(d.ServiceKey, typeof(CatalogBoundary)));
        var factory = registered.KeyedImplementationFactory!;
        services.Remove(registered);
        services.AddKeyedScoped<IDisplayNameDatabase>(typeof(CatalogBoundary),
            (sp, key) => new RecordingDatabase((IDisplayNameDatabase)factory(sp, key), _sent));
    }

    private sealed class RecordingDatabase(IDisplayNameDatabase inner, ConcurrentQueue<(string Kind, string Sql)> sent) : IDisplayNameDatabase
    {
        public string? Dialect => inner.Dialect;

        public Task<int> ExecuteAsync(string sql, IReadOnlyList<object?> values, CancellationToken ct)
        {
            sent.Enqueue(("execute", sql));
            return inner.ExecuteAsync(sql, values, ct);
        }

        public Task<Guid?> KeyAsync(string sql, IReadOnlyList<object?> values, CancellationToken ct)
        {
            sent.Enqueue(("key", sql));
            return inner.KeyAsync(sql, values, ct);
        }
    }
}
