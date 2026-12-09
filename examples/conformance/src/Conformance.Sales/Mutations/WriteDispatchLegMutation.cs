using Conformance.Sales.Entities;
using Conformance.Sales.Enums;
using Pragmatic.Actions.Mutation;

namespace Conformance.Sales.Mutations;

/// <summary>A leg of a dispatch, written as a child: no endpoint of its own.</summary>
[Mutation(Mode = MutationMode.Update)]
public partial class WriteDispatchLegMutation : Mutation<DispatchLeg>
{
    /// <summary>The key the merge pairs legs by.</summary>
    public Guid Id { get; init; }

    public string Stop { get; init; } = "";

    public DispatchState State { get; init; }
}
