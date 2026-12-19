using Showcase.Catalog.Infrastructure.Visibility;

namespace Showcase.Catalog.Entities;

/// <summary>
///     An inspection of a <see cref="Facility" />: the child of the row-visibility fixture (#1143), read beside its facility.
/// </summary>
/// <remarks>
///     It carries the three dimensions of its own, so an inspection of another site can sit under a facility the caller sees.
/// </remarks>
[Entity]
[Resource("inspections",
    Capabilities = ResourceCapabilities.Read | ResourceCapabilities.Update | ResourceCapabilities.Delete | ResourceCapabilities.List | ResourceCapabilities.Search)]
[Relation.ManyToOne<Facility>]
[VisibleBy<Organization>(nameof(OrganizationId))]
[VisibleBy<Site>(nameof(SiteId))]
[VisibleBy<Department>(nameof(DepartmentId))]
public partial class Inspection : IEntity
{
    [Required]
    public string Note { get; private set; } = "";

    public Guid OrganizationId { get; private set; }

    public Guid? SiteId { get; private set; }

    public Guid DepartmentId { get; private set; }
}
