namespace Pragmatic.Persistence.UserData;

/// <summary>A column of a <see cref="GridLayout" />.</summary>
public sealed record GridLayoutColumn
{
    /// <summary>The column's field, as the grid names it.</summary>
    public required string Field { get; init; }

    /// <summary>Its width in pixels; null for the grid's own.</summary>
    public int? Width { get; init; }

    /// <summary>Whether it is shown.</summary>
    public bool Visible { get; init; } = true;
}
