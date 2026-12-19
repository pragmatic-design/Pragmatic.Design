namespace Pragmatic.SourceGenerator.Features.Persistence.UserData.Models;

/// <summary>The operations an <c>[EnableUserData]</c> boundary publishes, each an action and a route over <c>UserData&lt;TBoundary&gt;</c>.</summary>
internal enum UserDataOperation
{
    /// <summary>The caller's documents of a kind, and those shared with them.</summary>
    List,

    /// <summary>One document the caller can see.</summary>
    Get,

    /// <summary>The caller's default of a kind: their own, else one shared with a role of theirs, else one shared with the tenant.</summary>
    Default,

    /// <summary>A new document of the caller's.</summary>
    Save,

    /// <summary>A change to a document of the caller's.</summary>
    Update,

    /// <summary>A document of the caller's shared read-only with a role or the tenant, or no longer shared.</summary>
    Share,

    /// <summary>A document of the caller's deleted.</summary>
    Delete,
}
