using Pragmatic.Persistence.Query;
using Pragmatic.Persistence.Query.Attributes;

namespace PragmaticEntities.Tests;

/// <summary>Parcels of a code prefix, sorted and filtered by their carrier's name in the caller's language (#1134).</summary>
[Query<Parcel>]
public partial class ParcelsByCarrierQuery
{
    [Filter(Operator = FilterOperator.StartsWith)]
    public string? Code { get; init; }

    [Filter(MapTo = "CarrierId", ByLabel = true)]
    public string? CarrierName { get; init; }

    [Sort(MapTo = "CarrierId", ByLabel = true)]
    public SortDirection? CarrierNameSort { get; init; }
}
