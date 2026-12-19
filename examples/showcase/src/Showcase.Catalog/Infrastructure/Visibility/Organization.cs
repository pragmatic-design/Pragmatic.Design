using Pragmatic.Persistence.Visibility;

namespace Showcase.Catalog.Infrastructure.Visibility;

/// <summary>The organizations a caller works for: one <c>organization</c> claim each.</summary>
public sealed class Organization : IVisibilityDimension<Guid>
{
    /// <inheritdoc />
    public static string ClaimType => "organization";
}
