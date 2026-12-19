using Pragmatic.Persistence.Visibility;

namespace Showcase.Catalog.Infrastructure.Visibility;

/// <summary>The departments a caller works in: one <c>department</c> claim each.</summary>
public sealed class Department : IVisibilityDimension<Guid>
{
    /// <inheritdoc />
    public static string ClaimType => "department";
}
