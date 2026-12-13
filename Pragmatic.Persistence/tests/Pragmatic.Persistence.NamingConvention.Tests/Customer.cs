using Pragmatic.Persistence.Entity;

namespace PragmaticNaming.Tests;

/// <summary>A customer of the sales: the table an order line's foreign key points at.</summary>
[Entity]
[BelongsTo<SalesBoundary>]
public partial class Customer : IEntity
{
    public string DisplayName { get; set; } = "";
}
