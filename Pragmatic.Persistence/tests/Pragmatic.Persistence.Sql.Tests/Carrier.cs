using Pragmatic.Internationalization.Types;
using Pragmatic.Persistence.Entity;

namespace PragmaticEntities.Tests;

/// <summary>Who carries a parcel: a lookup whose row shows its name, in the caller's language (<c>AParcelIsSortedByItsCarriersNameTests</c>).</summary>
[Entity]
[Lookup(Label = nameof(Name))]
public partial class Carrier : IEntity
{
    public LocalizedString Name { get; set; } = new();
}
