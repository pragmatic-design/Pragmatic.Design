using Pragmatic.Persistence.Associations;

namespace Showcase.Catalog.Entities;

/// <summary>
///     An amenity a property or a room type puts forward for a period: one link table for both, where each pair is declared and the save checks
///     every link written (#1140).
/// </summary>
/// <remarks>
///     <para>
///         The generator adds <c>ParentType</c>, <c>ParentId</c>, <c>ChildType</c> and <c>ChildId</c>. A link of an undeclared pair, to a record
///         the caller cannot see, or to a frozen amenity is refused; so is a second link of the same records and placement whose period meets
///         this one's.
///     </para>
///     <para>
///         Deleting a property takes its highlights with it. Deleting an amenity a property still highlights is refused, the default. A room
///         type's highlights stay when either side goes, and are no longer read.
///     </para>
/// </remarks>
[Entity]
[Associates<Property, Amenity>(OnParentDeleted = AssociationDelete.Cascade)]
[Associates<RoomType, Amenity>(OnParentDeleted = AssociationDelete.Hide, OnChildDeleted = AssociationDelete.Hide)]
public partial class Highlight : IEntity, ITenantEntity, ITemporalRelation
{
    /// <summary>Where the amenity is put forward (<c>headline</c>, <c>extra</c>): two placements of the same amenity do not overlap.</summary>
    [AssociationRole]
    public string Placement { get; set; } = "headline";

    /// <inheritdoc />
    public DateTimeOffset ValidFrom { get; set; }

    /// <inheritdoc />
    public DateTimeOffset? ValidTo { get; set; }

    // ITenantEntity — auto-set by TenantInterceptor on insert, filtered by TenantFilter
    public string TenantId { get; set; } = "";
}
