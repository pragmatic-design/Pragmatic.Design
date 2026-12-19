using System.Globalization;
using Pragmatic.Identity;

namespace Pragmatic.Persistence.Visibility;

/// <summary>
///     The caller's ids of a dimension, read from their claims: one claim of the dimension's <c>ClaimType</c> per id.
/// </summary>
/// <remarks>
///     A claim that does not parse as the dimension's key is not an id, and is left out rather than refused: a token carrying a malformed
///     value grants nothing by it.
/// </remarks>
public sealed class ClaimsVisibilityDimensionResolver : IVisibilityDimensionResolver
{
    /// <inheritdoc />
    public TKey[] Resolve<TDimension, TKey>(ICurrentUser user)
        where TDimension : IVisibilityDimension<TKey>
        where TKey : IParsable<TKey>
    {
        Ensure.Ensure.ThrowIfNull(user);
        if (!user.Claims.TryGetValue(TDimension.ClaimType, out var values))
            return [];

        var ids = new List<TKey>(values.Count);
        foreach (var value in values)
        {
            if (TKey.TryParse(value, CultureInfo.InvariantCulture, out var id))
                ids.Add(id);
        }

        return [.. ids];
    }
}
