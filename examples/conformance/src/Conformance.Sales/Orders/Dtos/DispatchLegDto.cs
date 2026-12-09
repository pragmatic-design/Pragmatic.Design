using Conformance.Sales.Entities;
using Conformance.Sales.Enums;
using Pragmatic.Mapping.Attributes;

namespace Conformance.Sales.Dtos;

/// <summary>A leg of a dispatch, as written.</summary>
[MapFrom<DispatchLeg>]
[GenerateProjection]
public partial record DispatchLegDto
{
    public Guid Id { get; init; }

    public string Stop { get; init; } = "";

    public DispatchState State { get; init; }
}
