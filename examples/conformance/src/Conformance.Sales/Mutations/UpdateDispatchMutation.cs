using Conformance.Sales.Dtos;
using Conformance.Sales.Entities;
using Conformance.Sales.Enums;
using Pragmatic.Actions.Mutation;
using Pragmatic.Endpoints;
using Pragmatic.Endpoints.Attributes;
using Pragmatic.Persistence.Entity;

namespace Conformance.Sales.Mutations;

/// <summary>
///     Changes a dispatch: a member left out is not written, so the state is the field of a patch.
/// </summary>
/// <remarks>
///     The case of the option a row already holds: an update that sends it back unchanged is not choosing it, and passes.
/// </remarks>
[Mutation(Mode = MutationMode.Update)]
[AllowAnonymous]
[Endpoint(HttpVerb.Put, "api/dispatches/{id}")]
[ReturnsDto<DispatchDto>]
public partial class UpdateDispatchMutation : Mutation<Dispatch>
{
    public required Guid Id { get; init; }

    public string? Reference { get; init; }

    public DispatchState? State { get; init; }
}
