using System.ComponentModel.DataAnnotations.Schema;
using Pragmatic.Persistence.Entity;

namespace PragmaticNaming.Tests;

/// <summary>
///     A review, on the documents engine: the collection <c>review_lines</c>, with the fields <c>customer_id</c> (the key of a relation that
///     crosses engines, so the key only), <c>product_code</c> and <c>is_deleted</c> derived from its members. The documents engine does not read
///     <c>[Column]</c>: the declared member keeps its property's name, <c>Sku</c>, which the convention does not rewrite either.
/// </summary>
[Entity]
[BelongsTo<ReviewsBoundary>]
[SoftDelete]
[Relation.ManyToOne<Customer>]
public partial class ReviewLine : IEntity
{
    public string ProductCode { get; set; } = "";

    [Column("SKU")]
    public string Sku { get; set; } = "";

    public int Stars { get; set; }
}
