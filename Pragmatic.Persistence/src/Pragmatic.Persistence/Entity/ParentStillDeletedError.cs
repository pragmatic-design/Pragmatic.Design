using Pragmatic.Result;

namespace Pragmatic.Persistence.Entity;

/// <summary>
///     A restore refused because the row points at a parent that is itself still soft-deleted: putting it back would make it
///     live under a parent that every read hides. Restore the parent first, which brings back what its own delete hid.
/// </summary>
public sealed record ParentStillDeletedError : Error
{
    /// <inheritdoc />
    public override string Code => "PARENT_STILL_DELETED";

    /// <inheritdoc />
    public override int StatusCode => 409;

    /// <inheritdoc />
    public override string Title => "The parent is still deleted";

    /// <summary>The type of the row being restored.</summary>
    public required string EntityType { get; init; }

    /// <summary>The type of the parent that is still deleted.</summary>
    public required string ParentType { get; init; }

    /// <summary>The parent's key, as text.</summary>
    public required string ParentId { get; init; }

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object>? Parameters => new Dictionary<string, object>
    {
        ["entityType"] = EntityType,
        ["parentType"] = ParentType,
        ["parentId"] = ParentId,
    };

    /// <inheritdoc />
    public override void WriteExtensions(IDictionary<string, object?> extensions)
    {
        extensions["entityType"] = EntityType;
        extensions["parentType"] = ParentType;
        extensions["parentId"] = ParentId;
    }

    /// <summary>The refusal for a <typeparamref name="TEntity" /> whose <typeparamref name="TParent" /> <paramref name="parentId" /> is still deleted.</summary>
    public static ParentStillDeletedError For<TEntity, TParent>(object parentId)
        => new() { EntityType = typeof(TEntity).Name, ParentType = typeof(TParent).Name, ParentId = parentId.ToString() ?? "" };
}
