using Pragmatic.Persistence.Entity;
using Pragmatic.Validation.Attributes;

namespace Conformance.Sales.Entities;

/// <summary>
///     A row that refers to another by its natural key — the case of <c>ToLogicKey</c>.
/// </summary>
/// <remarks>
///     The foreign key is <c>CurrencyCode</c>, a string, against <c>Currency.Code</c>: the generated
///     configuration says <c>HasPrincipalKey(e => e.Code)</c>, and the schema the migrator applies has the
///     constraint on that column.
/// </remarks>
[Entity]
[SoftDelete]
[Relation.ManyToOne<Currency>(ToLogicKey = true)]
public partial class PriceList : IEntity
{
    [Required]
    public string Name { get; private set; } = "";
}
