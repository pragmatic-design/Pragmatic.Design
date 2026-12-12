using Pragmatic.Persistence.Query;
using Pragmatic.Persistence.Query.Attributes;

namespace PragmaticEntities.Tests;

/// <summary>Shipments of a code prefix, sorted and filtered by the label of their state in the caller's language (#1134).</summary>
[Query<Shipment>]
public partial class ShipmentsByStateLabelQuery
{
    [Filter(Operator = FilterOperator.StartsWith)]
    public string? Code { get; init; }

    [Filter(MapTo = nameof(Shipment.State), ByLabel = true)]
    public string? StateLabel { get; init; }

    [Sort(MapTo = nameof(Shipment.State), ByLabel = true)]
    public SortDirection? StateLabelSort { get; init; }
}
