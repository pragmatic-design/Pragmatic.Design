using Pragmatic.Persistence.Visibility;

namespace PragmaticEntities.Tests;

/// <summary>A <c>[VisibleBy]</c> dimension keyed by a Guid: the regions a caller works in (<c>WorkOrder.RegionId</c>, which may be empty).</summary>
public sealed class Region : IVisibilityDimension<Guid>
{
    public static string ClaimType => "region";
}
