using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.OptionSets;

namespace PragmaticDocuments.Tests;

/// <summary>Where a consignment is: an option set, stored as its key. <c>AnOptionSetIsStoredAsItsKeyTests</c> writes and reads it.</summary>
[OptionSet]
public enum ConsignmentState
{
    Packed = 0,
    [Option("on-the-road")] Shipped = 1,
    Delivered = 2,
}

/// <summary>A consignment: its state is an option set, beside a nullable one; the documents engine stores both as keys.</summary>
[Entity]
public partial class Consignment : IEntity
{
    public string Code { get; set; } = "";

    public ConsignmentState State { get; set; }

    public ConsignmentState? Previous { get; set; }
}
