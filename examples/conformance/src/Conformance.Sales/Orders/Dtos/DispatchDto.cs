using Conformance.Sales.Entities;
using Conformance.Sales.Enums;
using Pragmatic.Mapping.Attributes;

namespace Conformance.Sales.Dtos;

/// <summary>A dispatch as written, its legs included.</summary>
[MapFrom<Dispatch>]
[GenerateProjection]
public partial record DispatchDto
{
    public Guid Id { get; init; }

    public string Reference { get; init; } = "";

    public DispatchState State { get; init; }

    public List<DispatchLegDto> Legs { get; init; } = [];
}
