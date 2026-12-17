namespace Pragmatic.Persistence.Freezing;

/// <summary>
///     A write a frozen record let through because the caller holds the entity's <c>WriteFrozen</c> permission: what the audit trail records,
///     in the save that made it.
/// </summary>
/// <param name="EntityType">The type of the row written: the frozen record's, or its child's.</param>
/// <param name="EntityId">The key of the row written.</param>
/// <param name="FrozenType">The type of the frozen record.</param>
/// <param name="FrozenId">The frozen record's key.</param>
/// <param name="Permission">The permission that let the write through.</param>
public sealed record FrozenWriteBypass(string EntityType, string EntityId, string FrozenType, string FrozenId, string Permission);
