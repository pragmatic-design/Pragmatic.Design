using Conformance.Sales.Entities;
using Pragmatic.Actions.Mutation;
using Pragmatic.Endpoints;
using Pragmatic.Endpoints.Attributes;

namespace Conformance.Sales.Mutations;

/// <summary>
///     Writes a row that refers to a currency by its code, not by its id.
/// </summary>
/// <remarks>
///     Nothing here checks that the code exists: the database does, through the foreign key on
///     <c>Currency.Code</c>. <c>TheNaturalKeyReference</c> measures that it is there.
/// </remarks>
[Mutation]
[AllowAnonymous]
[Endpoint(HttpVerb.Post, "api/price-lists")]
public partial class CreatePriceListMutation : Mutation<PriceList>
{
    public required string Name { get; init; }

    public required string CurrencyCode { get; init; }
}
