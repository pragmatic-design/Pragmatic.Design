namespace Pragmatic.SourceGenerator.Features.Actions.Models;

/// <summary>
///     A soft-deletable parent a restore checks first: the row stays deleted while the parent it points at is.
/// </summary>
internal sealed record RestoreParentModel
{
    /// <summary>The entity's key to the parent (e.g. "PropertyId").</summary>
    public required string ForeignKeyPropertyName { get; init; }

    /// <summary>Whether the key may be empty, which is no parent to check.</summary>
    public bool IsNullable { get; init; }

    /// <summary>The parent entity, fully qualified with <c>global::</c>.</summary>
    public required string ParentFullTypeName { get; init; }

    /// <summary>The parent's member the key holds: <c>PersistenceId</c>, or its logic key for a <c>ToLogicKey</c> relation.</summary>
    public required string ParentKeyMember { get; init; }
}
