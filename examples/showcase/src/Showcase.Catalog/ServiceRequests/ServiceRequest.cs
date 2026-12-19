using Showcase.Catalog.Infrastructure.Visibility;

namespace Showcase.Catalog.Entities;

/// <summary>
///     A request for service at a site: the third entity of the row-visibility fixture (#1143), the one whose rows a grid reads in thousands.
/// </summary>
[Entity]
[Resource("service-requests", Capabilities = ResourceCapabilities.All)]
[VisibleBy<Organization>(nameof(OrganizationId))]
[VisibleBy<Site>(nameof(SiteId))]
[VisibleBy<Department>(nameof(DepartmentId))]
public partial class ServiceRequest : IEntity
{
    [Required]
    public string Subject { get; private set; } = "";

    public Guid OrganizationId { get; private set; }

    public Guid? SiteId { get; private set; }

    public Guid DepartmentId { get; private set; }
}
