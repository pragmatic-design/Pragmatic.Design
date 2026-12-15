using Pragmatic.Persistence.Entity;
using Pragmatic.Validation.Attributes;

namespace Conformance.Sales.Entities;

/// <summary>
///     A row known by a natural key — the target of <c>TheNaturalKeyReference</c>.
/// </summary>
/// <remarks>
///     <para>
///         <c>Code</c> is what other rows refer to, not the Guid: <c>PriceList</c> stores <c>"EUR"</c>, and the
///         database checks it against this column.
///     </para>
///     <para>
///         ⚠️ Soft-deletable on purpose. A logic key is otherwise unique among the live rows only; once a relation
///         refers to it, it is unique for every row, deleted ones included, because a foreign key can only point at
///         a key that is.
///     </para>
/// </remarks>
[Entity]
[SoftDelete]
public partial class Currency : IEntity
{
    [Required]
    [LogicKey]
    public string Code { get; private set; } = "";

    [Required]
    public string Name { get; private set; } = "";
}
