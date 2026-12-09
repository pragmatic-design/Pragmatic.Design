using Conformance.Sales.Enums;
using Pragmatic.Persistence.Entity;

namespace Conformance.Sales.Entities;

/// <summary>A leg of a dispatch, written through it: the nested write of <c>TheInactiveOption</c>.</summary>
[Entity]
[PartOf<Dispatch>]
[Relation.ManyToOne<Dispatch>]
public partial class DispatchLeg : IEntity
{
    public string Stop { get; private set; } = "";

    public DispatchState State { get; private set; }
}
