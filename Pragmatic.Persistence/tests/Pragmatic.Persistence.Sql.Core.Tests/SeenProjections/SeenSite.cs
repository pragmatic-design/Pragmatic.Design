using Pragmatic.Persistence.Workload;

namespace Pragmatic.Persistence.Sql.Core.Tests.SeenProjections;

[Entity]
[Table("SeenSites")]
public sealed class SeenSite
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public Guid RegionId { get; set; }

    public SeenRegion? Region { get; set; }
}
