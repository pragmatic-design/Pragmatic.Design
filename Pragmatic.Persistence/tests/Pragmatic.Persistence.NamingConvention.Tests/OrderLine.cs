using System.ComponentModel.DataAnnotations.Schema;
using Pragmatic.Persistence.Entity;

namespace PragmaticNaming.Tests;

/// <summary>
///     A line of an order, on EF Core: <c>order_lines</c>, with <c>customer_id</c> (the relation's key), <c>product_code</c> and <c>is_deleted</c>
///     derived from its members, and <c>SKU</c> as <c>[Column]</c> names it.
/// </summary>
[Entity]
[BelongsTo<SalesBoundary>]
[SoftDelete]
[Relation.ManyToOne<Customer>]
public partial class OrderLine : IEntity
{
    public string ProductCode { get; set; } = "";

    [Column("SKU")]
    public string Sku { get; set; } = "";

    public int Quantity { get; set; }
}
