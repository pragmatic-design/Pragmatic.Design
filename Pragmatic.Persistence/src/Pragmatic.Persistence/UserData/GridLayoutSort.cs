namespace Pragmatic.Persistence.UserData;

/// <summary>A sort key of a <see cref="GridLayout" />.</summary>
public sealed record GridLayoutSort
{
    /// <summary>The field, as the grid names it.</summary>
    public required string Field { get; init; }

    /// <summary>Whether it sorts descending.</summary>
    public bool Desc { get; init; }
}
