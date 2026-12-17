namespace Pragmatic.Persistence.Freezing;

/// <summary>
///     What a save needs to know about a <c>[Freezable]</c> entity: the members a frozen record may still change, and the permission that
///     writes past the freeze. Registered by the generated module start (<see cref="FreezeRules" />).
/// </summary>
/// <param name="EntityType">The freezable entity.</param>
/// <param name="EditableWhenFrozen">Its members marked <c>[EditableWhenFrozen]</c>, by property name.</param>
/// <param name="WriteFrozenPermission">The permission that writes a frozen record anyway: <c>{boundary}.{entity}.write_frozen</c>.</param>
public sealed record FreezeRule(Type EntityType, IReadOnlyCollection<string> EditableWhenFrozen, string WriteFrozenPermission);
