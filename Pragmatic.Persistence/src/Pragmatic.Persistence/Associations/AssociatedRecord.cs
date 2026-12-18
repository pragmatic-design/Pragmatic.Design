using Pragmatic.Internationalization.Types;

namespace Pragmatic.Persistence.Associations;

/// <summary>One link of a record, as <see cref="AssociationListing" /> reads it: the record on the other side, named as it is named now.</summary>
/// <param name="LinkId">The link's key.</param>
/// <param name="Type">The name the other side's type is stored under.</param>
/// <param name="Id">The other side's key.</param>
/// <param name="DisplayName">The other side's display name, read with it; null when its type has none (<c>[HasDisplayName]</c>).</param>
/// <param name="Role">The link's role (<see cref="AssociationRoleAttribute" />); null when the association declares none.</param>
public sealed record AssociatedRecord(Guid LinkId, string Type, Guid Id, LocalizedString? DisplayName, object? Role);
