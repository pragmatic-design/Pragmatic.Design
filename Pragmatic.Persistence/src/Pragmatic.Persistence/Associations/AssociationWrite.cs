namespace Pragmatic.Persistence.Associations;

/// <summary>A row a save writes, described by its engine for <see cref="AssociationWriteJudge" />.</summary>
/// <param name="Entity">The row.</param>
/// <param name="Kind">What the save does to it.</param>
public readonly record struct AssociationWrite(object Entity, AssociationWriteKind Kind);
