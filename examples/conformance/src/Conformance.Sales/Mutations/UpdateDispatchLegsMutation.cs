using Conformance.Sales.Dtos;
using Conformance.Sales.Entities;
using Pragmatic.Actions.Mutation;
using Pragmatic.Endpoints;
using Pragmatic.Endpoints.Attributes;
using Pragmatic.Persistence.Entity;

namespace Conformance.Sales.Mutations;

/// <summary>Rewrites a dispatch's legs, merged by key: the nested write whose children choose an option too.</summary>
[Mutation(Mode = MutationMode.Update)]
[AllowAnonymous]
[Endpoint(HttpVerb.Put, "api/dispatches/{id}/legs")]
[ReturnsDto<DispatchDto>]
public partial class UpdateDispatchLegsMutation : Mutation<Dispatch>
{
    public required Guid Id { get; init; }

    /// <summary>The complete set of legs the dispatch must have after the operation.</summary>
    public required List<WriteDispatchLegMutation> Legs { get; init; }
}
