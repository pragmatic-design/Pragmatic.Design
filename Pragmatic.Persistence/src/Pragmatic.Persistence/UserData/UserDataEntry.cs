using System.Text.Json;

namespace Pragmatic.Persistence.UserData;

/// <summary>A document of a user's profile data, as the routes of an <see cref="EnableUserDataAttribute" /> boundary answer it.</summary>
public sealed record UserDataEntry
{
    /// <summary>The document's id.</summary>
    public required Guid Id { get; init; }

    /// <summary>Its kind.</summary>
    public required string Kind { get; init; }

    /// <summary>What it was saved for; null for nothing.</summary>
    public string? Target { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>Whether it is a default: its owner's, or, shared, of those it is shared with.</summary>
    public bool IsDefault { get; init; }

    /// <summary>The role it is shared with; null when it is not.</summary>
    public string? SharedWithRole { get; init; }

    /// <summary>Whether it is shared with the whole tenant.</summary>
    public bool SharedWithTenant { get; init; }

    /// <summary>Whether it is someone else's, shared with the caller: it can be read and not changed.</summary>
    public bool ReadOnly { get; init; }

    /// <summary>The payload.</summary>
    public required JsonElement Payload { get; init; }

    /// <summary>When it last changed.</summary>
    public DateTimeOffset UpdatedAt { get; init; }
}
