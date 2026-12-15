using System.ComponentModel.DataAnnotations.Schema;
using Pragmatic.Persistence.Entity;

namespace PragmaticNaming.Tests;

/// <summary>
///     A line of stock, on the Sql engine: <c>stock_lines</c>, with <c>shelf_id</c> (the relation's key), <c>product_code</c> and
///     <c>is_deleted</c> derived from its members, and <c>SKU</c> as <c>[Column]</c> names it.
/// </summary>
[Entity]
[BelongsTo<WarehouseBoundary>]
[SoftDelete]
[Relation.ManyToOne<Shelf>]
public partial class StockLine : IEntity
{
    public string ProductCode { get; set; } = "";

    [Column("SKU")]
    public string Sku { get; set; } = "";

    public int OnHand { get; set; }
}
