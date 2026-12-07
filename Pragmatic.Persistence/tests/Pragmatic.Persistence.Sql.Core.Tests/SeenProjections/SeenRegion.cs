using Pragmatic.Persistence.Workload;

namespace Pragmatic.Persistence.Sql.Core.Tests.SeenProjections;

/// <summary>Two navigations away from a visit, with a rule of its own: a projection that reads its name joins it with that rule.</summary>
[Entity]
[Table("SeenRegions")]
[VisibleWhen<OpenSeenRegions>]
public sealed class SeenRegion
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public bool IsClosed { get; set; }
}
