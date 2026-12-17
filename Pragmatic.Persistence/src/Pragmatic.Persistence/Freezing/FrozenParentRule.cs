namespace Pragmatic.Persistence.Freezing;

/// <summary>
///     A child frozen with its parent: a part of a <c>[Freezable]</c> entity's aggregate (<c>[PartOf]</c>), or a child of one of its traits
///     (a comment, a tag, an attachment, a note). A save refuses to add, change or remove it while the parent is frozen.
/// </summary>
/// <param name="ChildType">The child entity.</param>
/// <param name="ParentType">The freezable parent.</param>
/// <param name="ParentKey">The parent's key the child holds; null when it holds none.</param>
public sealed record FrozenParentRule(Type ChildType, Type ParentType, Func<object, Guid?> ParentKey);
