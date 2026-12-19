using Pragmatic.Persistence.Visibility;

namespace Showcase.Catalog.Infrastructure.Visibility;

/// <summary>The sites a caller works at: one <c>site</c> claim each. A row with no site is every caller's.</summary>
public sealed class Site : IVisibilityDimension<Guid>
{
    /// <inheritdoc />
    public static string ClaimType => "site";
}
