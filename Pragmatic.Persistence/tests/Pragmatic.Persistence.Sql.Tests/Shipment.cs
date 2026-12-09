using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.OptionSets;

namespace PragmaticEntities.Tests;

/// <summary>Where a shipment is: an option set, stored as its key. <c>AnOptionSetIsStoredAsItsKeyTests</c> writes and reads it.</summary>
[OptionSet]
public enum ShipmentState
{
    Packed = 0,
    [Option("on-the-road")] Shipped = 1,
    Delivered = 2,
}

/// <summary>A shipment: its state is an option set, beside a nullable one; the Sql engine stores both as keys.</summary>
[Entity]
public partial class Shipment : IEntity
{
    public string Code { get; set; } = "";

    public ShipmentState State { get; set; }

    public ShipmentState? Previous { get; set; }
}
