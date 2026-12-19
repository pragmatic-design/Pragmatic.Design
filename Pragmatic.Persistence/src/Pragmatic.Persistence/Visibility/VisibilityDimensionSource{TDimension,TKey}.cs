namespace Pragmatic.Persistence.Visibility;

/// <summary>The source of a dimension's ids by name (<see cref="IVisibilityDimensionSource" />): the generated registration names it.</summary>
/// <param name="name">The dimension's full type name, as the generated statements name it.</param>
public sealed class VisibilityDimensionSource<TDimension, TKey>(string name) : IVisibilityDimensionSource
    where TDimension : IVisibilityDimension<TKey>
    where TKey : IParsable<TKey>
{
    /// <inheritdoc />
    public string Name { get; } = name;

    /// <inheritdoc />
    public Array Ids(CallerVisibility caller)
    {
        Ensure.Ensure.ThrowIfNull(caller);
        return caller.Of<TDimension, TKey>();
    }
}
