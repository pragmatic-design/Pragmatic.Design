using Pragmatic.Persistence.Entity;

namespace PragmaticEntities.Tests;

/// <summary>A mooring, in the harbour whose code it holds (<c>HarbourCode</c>, not <c>HarbourId</c>: #1174).</summary>
[Entity]
[Relation.ManyToOne<Harbour>(ToLogicKey = true)]
public partial class Mooring : IEntity
{
    public string Berth { get; set; } = "";
}
