namespace Pragmatic.Persistence.UserData;

/// <summary>
///     A document of a user's profile data, as <c>__UserData</c> holds it on every store.
/// </summary>
/// <remarks>
///     ⚠️ "No value" is the empty string, never null, in <see cref="TenantId" />, <see cref="Target" /> and <see cref="SharedWithRole" />: every
///     engine compares a column with a parameter, and a null on either side compares as unknown on some of them.
/// </remarks>
public sealed class UserDataRecord
{
    /// <summary>The longest name a document may have.</summary>
    public const int MaxNameLength = 200;

    /// <summary>The longest kind, target and role.</summary>
    public const int MaxKeyLength = 128;

    /// <summary>The document's id.</summary>
    public Guid Id { get; set; }

    /// <summary>The tenant the owner saved it in; empty without one.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>The user who saved it, and the only one who may change it.</summary>
    public string OwnerId { get; set; } = "";

    /// <summary>The kind (<c>grid-layout</c>, or one declared with <see cref="UserDataAttribute" />).</summary>
    public string Kind { get; set; } = "";

    /// <summary>What it was saved for, such as a grid's id; empty for none.</summary>
    public string Target { get; set; } = "";

    /// <summary>The name its owner gave it.</summary>
    public string Name { get; set; } = "";

    /// <summary>Whether it is its owner's default for its kind and target; shared, the default of those it is shared with.</summary>
    public bool IsDefault { get; set; }

    /// <summary>The role it is shared with, read-only; empty when it is not.</summary>
    public string SharedWithRole { get; set; } = "";

    /// <summary>Whether it is shared with the whole tenant, read-only.</summary>
    public bool SharedWithTenant { get; set; }

    /// <summary>The payload, as its kind's type writes it.</summary>
    public string Payload { get; set; } = "";

    /// <summary>When it was saved.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When it last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Whether it is shared with anyone.</summary>
    public bool IsShared => SharedWithTenant || SharedWithRole.Length > 0;
}
