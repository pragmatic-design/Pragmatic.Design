using Pragmatic.Persistence.Entity;

namespace PragmaticEntities.Tests;

/// <summary>
///     A work order seen by the regions and teams of its caller (<c>[VisibleBy]</c>, #1143): its team among theirs, and its region among theirs
///     or none.
/// </summary>
[Entity]
[VisibleBy<Region>(nameof(RegionId))]
[VisibleBy<Team>(nameof(TeamId))]
public partial class WorkOrder : IEntity
{
    public string Code { get; set; } = "";

    public Guid? RegionId { get; set; }

    public int TeamId { get; set; }
}
