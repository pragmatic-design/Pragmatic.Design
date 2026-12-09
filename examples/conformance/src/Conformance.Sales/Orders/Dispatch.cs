using Conformance.Sales.Enums;
using Pragmatic.Persistence.Entity;

namespace Conformance.Sales.Entities;

/// <summary>
///     A dispatch and its legs, each with a state chosen from an option set: the root and the nested child of
///     <c>TheInactiveOption</c>.
/// </summary>
[Entity]
[Relation.OneToMany<DispatchLeg>.WithNavigation("Legs")]
public partial class Dispatch : IEntity
{
    public string Reference { get; private set; } = "";

    public DispatchState State { get; private set; }
}
