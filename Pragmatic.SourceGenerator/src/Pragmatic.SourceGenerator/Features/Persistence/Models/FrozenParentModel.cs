namespace Pragmatic.SourceGenerator.Features.Persistence.Models;

/// <summary>
///     A <c>[Freezable]</c> parent an entity is a part of: the save refuses to write the part while the parent is frozen.
/// </summary>
/// <param name="ParentFullTypeName">The parent, fully qualified with <c>global::</c>.</param>
/// <param name="ForeignKeyPropertyName">The part's key to the parent's <c>PersistenceId</c>.</param>
internal sealed record FrozenParentModel(string ParentFullTypeName, string ForeignKeyPropertyName);
