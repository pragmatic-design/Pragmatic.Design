using Pragmatic.Persistence.Visibility;

namespace PragmaticEntities.Tests;

/// <summary>A <c>[VisibleBy]</c> dimension keyed by an int: the teams a caller works in (<c>WorkOrder.TeamId</c>, always set).</summary>
public sealed class Team : IVisibilityDimension<int>
{
    public static string ClaimType => "team";
}
