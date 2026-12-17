namespace Pragmatic.Persistence.RecycleBin;

/// <summary>A row of a boundary's recycle bin: what was deleted, by whom and when.</summary>
public sealed record RecycleBinEntry
{
    /// <summary>The entity's type, as the restore route names it (<c>Property</c>, <c>RoomType</c>).</summary>
    public required string Type { get; init; }

    /// <summary>The row's key, which the restore route takes.</summary>
    public required Guid Id { get; init; }

    /// <summary>What a person reads to recognize the row. The key, for an entity that declares no name.</summary>
    public required string Name { get; init; }

    /// <summary>Who deleted it, as the soft delete recorded them; null when nobody was signed in.</summary>
    public string? DeletedBy { get; init; }

    /// <summary>When it was deleted.</summary>
    public required DateTimeOffset DeletedAt { get; init; }

    /// <summary>Whether the bin can restore it: false for a type the boundary has no restore for.</summary>
    public required bool Restorable { get; init; }
}
