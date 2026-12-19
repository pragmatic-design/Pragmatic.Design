using Pragmatic.Identity;

namespace Pragmatic.Persistence.Visibility;

/// <summary>
///     The ids of a dimension a caller works in: their organizations, their sites, their departments.
/// </summary>
/// <remarks>
///     The default, <see cref="ClaimsVisibilityDimensionResolver" />, reads them from the caller's claims. Register another to read them from
///     a table instead; it is asked once per dimension per request, and what it answers is bound to the query as a parameter.
/// </remarks>
public interface IVisibilityDimensionResolver
{
    /// <summary>The caller's ids of <typeparamref name="TDimension" />; empty when they work in none.</summary>
    TKey[] Resolve<TDimension, TKey>(ICurrentUser user)
        where TDimension : IVisibilityDimension<TKey>
        where TKey : IParsable<TKey>;
}
