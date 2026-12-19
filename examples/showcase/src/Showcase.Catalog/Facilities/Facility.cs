using Showcase.Catalog.Infrastructure.Visibility;

namespace Showcase.Catalog.Entities;

/// <summary>
///     A facility of the hotel group (a laundry, a kitchen, a boiler room): the parent of the row-visibility fixture (#1143).
/// </summary>
/// <remarks>
///     Each of the three entities of the fixture, this one, <see cref="Inspection" /> and <see cref="ServiceRequest" />, belongs to an
///     organization, to a site or to none, and to a department. A caller sees the rows of their own organizations, sites and departments,
///     and a row with no site is everyone's.
/// </remarks>
[Entity]
[Resource("facilities", Capabilities = ResourceCapabilities.All)]
[VisibleBy<Organization>(nameof(OrganizationId))]
[VisibleBy<Site>(nameof(SiteId))]
[VisibleBy<Department>(nameof(DepartmentId))]
[Relation.OneToMany<Inspection>]
public partial class Facility : IEntity
{
    [Required]
    public string Name { get; private set; } = "";

    public Guid OrganizationId { get; private set; }

    /// <summary>The site the facility is at; none for one the whole organization shares.</summary>
    public Guid? SiteId { get; private set; }

    public Guid DepartmentId { get; private set; }
}
