namespace Pragmatic.Persistence.Freezing;

/// <summary>
///     One row of a save, as the freeze sees it: the entity, what the save does to it, whether it was frozen when read, and the members it
///     changes. Each engine describes its own entries this way, and <see cref="FrozenWriteJudge" /> decides for all of them.
/// </summary>
/// <param name="Entity">The entity written.</param>
/// <param name="Kind">What the save does to it.</param>
/// <param name="WasFrozen">Whether the record was frozen as the save read it (false for an added one).</param>
/// <param name="ChangedMembers">The members a modified entity changes, by property name (a complex type by its own name); empty otherwise.</param>
public sealed record FrozenWrite(object Entity, FrozenWriteKind Kind, bool WasFrozen, IReadOnlyCollection<string> ChangedMembers);
