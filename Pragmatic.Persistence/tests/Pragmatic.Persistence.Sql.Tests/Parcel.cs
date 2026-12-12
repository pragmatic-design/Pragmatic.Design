using Pragmatic.Persistence.Entity;

namespace PragmaticEntities.Tests;

/// <summary>A parcel, by the carrier that takes it: a foreign key to a lookup that names its label (<c>AParcelIsSortedByItsCarriersNameTests</c>).</summary>
[Entity]
[Relation.ManyToOne<Carrier>]
public partial class Parcel : IEntity
{
    public string Code { get; set; } = "";
}
