using Pragmatic.Result;

namespace Pragmatic.Persistence.Entity;

/// <summary>
///     A write refused because it reaches a frozen record (<c>[Freezable]</c>): the record itself, or a part of its aggregate or a trait's child
///     of it (a comment, a tag, an attachment, a note). One code for every path the write took, so a client tells it apart without knowing which.
/// </summary>
/// <remarks>
///     Raised at save time by every engine, inside a <c>PersistenceRuleViolationException</c>, as the other rules a save enforces are. Unfreeze the
///     record first, or write with the entity's <c>WriteFrozen</c> permission, which the audit trail records.
/// </remarks>
public sealed record FrozenRecordError : Error
{
    /// <inheritdoc />
    public override string Code => "RECORD_FROZEN";

    /// <inheritdoc />
    public override int StatusCode => 409;

    /// <inheritdoc />
    public override string Title => "The record is frozen";

    /// <summary>The type of the row the write changed: the frozen record's own, or its child's.</summary>
    public required string EntityType { get; init; }

    /// <summary>The type of the frozen record.</summary>
    public required string FrozenType { get; init; }

    /// <summary>The frozen record's key, as text.</summary>
    public required string FrozenId { get; init; }

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object>? Parameters => new Dictionary<string, object>
    {
        ["entityType"] = EntityType,
        ["frozenType"] = FrozenType,
        ["frozenId"] = FrozenId,
    };

    /// <inheritdoc />
    public override void WriteExtensions(IDictionary<string, object?> extensions)
    {
        extensions["entityType"] = EntityType;
        extensions["frozenType"] = FrozenType;
        extensions["frozenId"] = FrozenId;
    }
}
