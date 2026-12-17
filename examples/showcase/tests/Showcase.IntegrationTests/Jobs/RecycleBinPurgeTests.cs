using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Jobs;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Query.Filters;
using Pragmatic.Persistence.Repository;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog;
using Showcase.Catalog.Entities;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Jobs;

/// <summary>
///     The catalogue bin's retention job deletes for good what was deleted longer ago than the retention, and nothing else.
/// </summary>
/// <remarks>
///     <para>
///         The host is this class's own, with <c>Pragmatic:RecycleBin:Catalog:RetentionDays</c> at 10 under the attribute's 30: a row deleted
///         20 days ago goes only because the configuration is read, which makes the override measured and not assumed.
///     </para>
///     <para>
///         The job runs over every tenant, as the scheduler runs it. The rows it is asked about are this class's, and nothing else in the suite
///         backdates a catalogue deletion.
///     </para>
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
[Trait("Category", "Integration")]
public sealed class RecycleBinPurgeTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const string Tenant = "test-tenant";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private ShowcaseWebFactory _factory = null!;
    private HttpClient _client = null!;

    private IServiceProvider Services => _factory.Services;

    public Task InitializeAsync()
    {
        _factory = new ShowcaseWebFactory(fixture, new Dictionary<string, string?> { ["Pragmatic:RecycleBin:Catalog:RetentionDays"] = "10" });
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Tenant-Id", Tenant);
        _client.DefaultRequestHeaders.Add("X-User-Id", "purge-user");
        _client.DefaultRequestHeaders.Add("X-User-Name", "Purge User");
        _client.DefaultRequestHeaders.Add("X-User-Permissions", "catalog.*");
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync().ConfigureAwait(false);
    }

    [Fact]
    public async Task ARowDeletedLongerAgoThanTheRetention_IsPurged_AndARecentOneStays()
    {
        var (_, expired) = await CreatePropertyWithRoomType();
        var (_, recent) = await CreatePropertyWithRoomType();
        await DeleteRoomType(expired);
        await DeleteRoomType(recent);
        await Backdate<RoomType>(expired, DateTimeOffset.UtcNow.AddDays(-20));
        await Backdate<RoomType>(recent, DateTimeOffset.UtcNow.AddDays(-5));

        await RunThePurge();

        (await Find<RoomType>(expired)).Should().BeNull("deleted 20 days ago, past the 10 the configuration sets");
        (await Find<RoomType>(recent)).Should().NotBeNull("deleted 5 days ago, inside the retention");
    }

    /// <summary>
    ///     A property whose room type is still in the bin, inside the retention, is kept: removing it would leave the room type pointing at
    ///     nothing, and its restore with no parent to come back under.
    /// </summary>
    [Fact]
    public async Task AnExpiredRowSomethingStillPointsAt_IsKept_UntilItsReferrerExpiresToo()
    {
        var (property, roomType) = await CreatePropertyWithRoomType();
        await DeleteRoomType(roomType);
        (await _client.DeleteAsync($"/api/properties/{property}")).IsSuccessStatusCode.Should().BeTrue();
        await Backdate<Property>(property, DateTimeOffset.UtcNow.AddDays(-20));

        await RunThePurge();

        (await Find<Property>(property)).Should().NotBeNull("its room type, deleted today, still points at it");

        await Backdate<RoomType>(roomType, DateTimeOffset.UtcNow.AddDays(-20));
        await RunThePurge();

        (await Find<RoomType>(roomType)).Should().BeNull("the control: expired too, the room type goes first");
        (await Find<Property>(property)).Should().BeNull("and then nothing holds the property");
    }

    private async Task RunThePurge()
    {
        using var scope = Services.CreateScope();
        var job = scope.ServiceProvider.GetRequiredService<PurgeCatalogRecycleBinJob>();
        await job.ExecuteAsync(
            new JobContext(Guid.NewGuid(), typeof(PurgeCatalogRecycleBinJob).FullName!, DateTimeOffset.UtcNow, Attempt: 0, MaxAttempts: 1),
            CancellationToken.None);
    }

    private async Task DeleteRoomType(Guid id)
        => (await _client.DeleteAsync($"/api/catalog/room-types/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);

    /// <summary>The row, past every filter; null when there is none.</summary>
    /// <remarks>Soft delete is lifted twice, by the caller and by its name, as <see cref="AttachmentRows" /> explains.</remarks>
    private async Task<T?> Find<T>(Guid id) where T : class, IEntity
    {
        using var tenant = TenantScope.BeginScope(Tenant);
        using var scope = Services.CreateScope();
        var filters = scope.ServiceProvider.GetRequiredService<IQueryFilterToggle>();
        using var all = filters.DisableAll();
        using var softDelete = filters.DisableQueryFilter("SoftDelete");
        return await scope.ServiceProvider.GetRequiredService<IReadRepository<T>>().GetByIdAsync(id);
    }

    /// <summary>Moves a soft-deleted row's deletion back to <paramref name="deletedAt" />.</summary>
    private async Task Backdate<T>(Guid id, DateTimeOffset deletedAt) where T : class, IEntity, ISoftDelete
    {
        using var tenant = TenantScope.BeginScope(Tenant);
        using var scope = Services.CreateScope();
        var filters = scope.ServiceProvider.GetRequiredService<IQueryFilterToggle>();
        using var all = filters.DisableAll();
        using var softDelete = filters.DisableQueryFilter("SoftDelete");
        var rows = scope.ServiceProvider.GetRequiredService<IRepository<T>>();
        var row = await rows.GetByIdAsync(id) ?? throw new InvalidOperationException($"no {typeof(T).Name} {id}");
        row.DeletedAt = deletedAt;
        rows.Update(row);
        await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(typeof(CatalogBoundary)).SaveChangesAsync();
    }

    private async Task<(Guid PropertyId, Guid RoomTypeId)> CreatePropertyWithRoomType()
    {
        var property = await Created(await _client.PostAsJsonAsync("/api/properties", new
        {
            code = $"PU-{Guid.NewGuid():N}"[..12],
            name = "Purged Hotel",
            city = "Bologna",
            country = "IT",
            starRating = 3,
        }, Json));
        var propertyId = property.GetProperty("id").GetGuid();

        var roomType = await Created(await _client.PostAsJsonAsync("/api/room-types", new
        {
            propertyId,
            name = "Purged Suite",
            code = $"P{Guid.NewGuid():N}"[..6],
            maxOccupancy = 2,
            baseRate = 120.00m,
            currency = "EUR",
            totalRooms = 4,
        }, Json));
        return (propertyId, roomType.GetProperty("id").GetGuid());
    }

    private static async Task<JsonElement> Created(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(body);
        return JsonDocument.Parse(body).RootElement;
    }
}
