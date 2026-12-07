using Pragmatic.Persistence.Workload;

namespace Pragmatic.Persistence.Sql.Core.Tests.SeenProjections;

[Entity]
[Table("SeenVisits")]
public sealed class SeenVisit
{
    public Guid Id { get; set; }

    public string Note { get; set; } = "";

    public Guid SiteId { get; set; }

    public SeenSite? Site { get; set; }
}
