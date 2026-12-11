using Pragmatic.Mapping.Attributes;
using Pragmatic.Persistence.OptionSets;

namespace PragmaticEntities.Tests;

/// <summary>A shipment with the label of its states beside their keys, in the caller's language: <c>AnOptionLabelIsReadInTheCallersLanguageTests</c>.</summary>
[MapFrom<Shipment>]
public partial class ShipmentLabelDto
{
    public string Code { get; set; } = "";

    public ShipmentState State { get; set; }

    [OptionLabel("State")]
    public string StateLabel { get; set; } = "";

    [OptionLabel("Previous")]
    public string? PreviousLabel { get; set; }
}
