namespace Pragmatic.Persistence.Entity;

/// <summary>
///     Marks a member of a <c>[Freezable]</c> entity that may still change while the record is frozen: an internal note, a search keyword,
///     anything the freeze does not vouch for.
/// </summary>
/// <remarks>
///     Every other member is refused on a frozen record. On an entity without <c>[Freezable]</c> the attribute means nothing, and the
///     generator says so.
/// </remarks>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class EditableWhenFrozenAttribute : Attribute;
