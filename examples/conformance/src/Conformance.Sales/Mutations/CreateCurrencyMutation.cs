using Conformance.Sales.Entities;
using Pragmatic.Actions.Mutation;
using Pragmatic.Endpoints;
using Pragmatic.Endpoints.Attributes;

namespace Conformance.Sales.Mutations;

/// <summary>
///     Writes the row <c>TheNaturalKeyReference</c> refers to by its code.
/// </summary>
[Mutation]
[AllowAnonymous]
[Endpoint(HttpVerb.Post, "api/currencies")]
public partial class CreateCurrencyMutation : Mutation<Currency>
{
    public required string Code { get; init; }

    public required string Name { get; init; }
}
