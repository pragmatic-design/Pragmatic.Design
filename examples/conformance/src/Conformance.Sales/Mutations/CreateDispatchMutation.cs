using Conformance.Sales.Dtos;
using Conformance.Sales.Entities;
using Conformance.Sales.Enums;
using Pragmatic.Actions.Mutation;
using Pragmatic.Endpoints;
using Pragmatic.Endpoints.Attributes;
using Pragmatic.Persistence.Entity;

namespace Conformance.Sales.Mutations;

/// <summary>Creates a dispatch in a state chosen from its option set, with its legs.</summary>
/// <remarks>
///     ⚠️ <c>[AllowAnonymous]</c> as in the other cells: authorization has its own, and bringing it in here would tie this case to a
///     permission.
/// </remarks>
[Mutation(Mode = MutationMode.Create)]
[AllowAnonymous]
[Endpoint(HttpVerb.Post, "api/dispatches")]
[ReturnsDto<DispatchDto>]
public partial class CreateDispatchMutation : Mutation<Dispatch>
{
    public required string Reference { get; init; }

    public required DispatchState State { get; init; }

    public List<WriteDispatchLegMutation> Legs { get; init; } = [];
}
