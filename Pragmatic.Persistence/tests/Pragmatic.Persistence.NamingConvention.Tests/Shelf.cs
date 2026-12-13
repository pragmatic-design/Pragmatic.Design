using Pragmatic.Persistence.Entity;

namespace PragmaticNaming.Tests;

/// <summary>A shelf of the warehouse: the table a stock line's foreign key points at.</summary>
[Entity]
[BelongsTo<WarehouseBoundary>]
public partial class Shelf : IEntity
{
    public string ShelfCode { get; set; } = "";
}
