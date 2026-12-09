using Pragmatic.Persistence.OptionSets;

namespace Conformance.Sales.Enums;

/// <summary>
///     Where a dispatch, or one of its legs, is: an option set with one option no longer offered.
/// </summary>
/// <remarks>
///     <c>Held</c> is kept for the rows that already hold it, and a write may no longer choose it. That is the case of
///     <c>TheInactiveOption</c>: refused when a write sets it, kept when a row keeps it.
/// </remarks>
[OptionSet]
public enum DispatchState
{
    Planned = 0,

    [Option("on-the-road")]
    Moving = 1,

    Delivered = 2,

    [Option(Active = false)]
    Held = 3,
}
