using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Associations;
using Pragmatic.Persistence.Repository;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog;
using Showcase.Catalog.Entities;

namespace Showcase.IntegrationTests.EntityPersistence;

/// <summary>
///     What the <see cref="Highlight" /> tests write and read, under a tenant of their own: the records over HTTP, the links through the repository
///     and the boundary's unit of work, so that every engine's save judges them.
/// </summary>
internal sealed class Associations(IServiceProvider services, HttpClient client, string tenant)
{
    public static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public HttpClient Client => client;

    public string Tenant => tenant;

    public async Task<Guid> PropertyAsync(string name = "Harbour View")
    {
        var code = $"HL{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        return await CreatedAsync("/api/properties", new { code, name, city = "Rimini", country = "IT", starRating = 3 });
    }

    public Task<Guid> RoomTypeAsync(Guid propertyId)
        => CreatedAsync("/api/room-types", new { propertyId, name = "Highlight Room", code = $"H{Guid.NewGuid():N}"[..4], baseRate = 100m, totalRooms = 5 });

    public Task<Guid> AmenityAsync()
        => CreatedAsync("/api/amenities", new { name = $"HL-{Guid.NewGuid():N}"[..18], category = "General", iconName = "wifi" });

    /// <summary>Writes one link and saves it.</summary>
    public async Task<Guid> LinkAsync(string parentType, Guid parentId, string childType, Guid childId, string placement = "headline",
        DateTimeOffset? from = null, DateTimeOffset? to = null)
    {
        using var scope = TenantScope.BeginScope(tenant);
        using var request = services.CreateScope();
        var link = Highlight.Create();
        link.ParentType = parentType;
        link.ParentId = parentId;
        link.ChildType = childType;
        link.ChildId = childId;
        link.Placement = placement;
        link.ValidFrom = from ?? Start;
        link.ValidTo = to;
        request.ServiceProvider.GetRequiredService<IRepository<Highlight>>().Add(link);
        await SaveAsync(request.ServiceProvider);
        return link.PersistenceId;
    }

    /// <summary>Deletes a record through its repository; a soft-deleted one is a delete to the save too.</summary>
    public async Task DeleteAsync<T>(Guid id) where T : class, Pragmatic.Persistence.Entity.IEntity
    {
        using var scope = TenantScope.BeginScope(tenant);
        using var request = services.CreateScope();
        var repository = request.ServiceProvider.GetRequiredService<IRepository<T>>();
        var record = await repository.GetByIdAsync(id) ?? throw new InvalidOperationException($"no {typeof(T).Name} {id}");
        repository.Remove(record);
        await SaveAsync(request.ServiceProvider);
    }

    /// <summary>The link as the tenant reads it; null when it is gone.</summary>
    public async Task<Highlight?> ReadLinkAsync(Guid id)
    {
        using var scope = TenantScope.BeginScope(tenant);
        using var request = services.CreateScope();
        return await request.ServiceProvider.GetRequiredService<IReadRepository<Highlight>>().GetByIdAsync(id);
    }

    /// <summary>The links of a record, as the generated read pages them.</summary>
    public async Task<IReadOnlyList<AssociatedRecord>> ListAsync(AssociationSide side, string type, Guid id, int page = 1, int pageSize = 20)
    {
        using var scope = TenantScope.BeginScope(tenant);
        using var request = services.CreateScope();
        var read = await Highlight.ListAssociationsAsync(request.ServiceProvider, side, type, id, page, pageSize);
        read.IsSuccess.Should().BeTrue(read.Error?.ToString());
        return read.Items;
    }

    /// <summary>Why the save was refused; fails when it was not.</summary>
    public static async Task<AssociationRefusal> RefusalOfAsync(Func<Task> save)
    {
        try
        {
            await save();
        }
        catch (PersistenceRuleViolationException violation) when (violation.Error is AssociationError refused)
        {
            return refused.Reason;
        }

        throw new InvalidOperationException("The save was not refused.");
    }

    private static Task SaveAsync(IServiceProvider services)
        => services.GetRequiredKeyedService<IUnitOfWork>(typeof(CatalogBoundary)).SaveChangesAsync();

    private async Task<Guid> CreatedAsync(string route, object body)
    {
        var response = await client.PostAsJsonAsync(route, body);
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().BeOneOf([HttpStatusCode.OK, HttpStatusCode.Created], text);
        return JsonDocument.Parse(text).RootElement.GetProperty("id").GetGuid();
    }
}
