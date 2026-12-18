using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Models;

/// <summary>
///     What <c>[Associates&lt;TParent, TChild&gt;]</c> declares on an entity (#1140): its pairs, its role member, and whether a link has a period.
/// </summary>
/// <param name="Pairs">
///     The pairs, in declaration order. Empty when the entity was read from a referenced assembly's metadata, which carries only that it is one:
///     enough for its columns.
/// </param>
/// <param name="RoleMember">The member marked <c>[AssociationRole]</c>; null without one.</param>
/// <param name="RoleTypeName">The role member's type, fully qualified; null without one.</param>
/// <param name="IsTemporal">Whether the entity is an <c>ITemporalRelation</c>: two links of the same records and role may not overlap.</param>
internal sealed record AssociationModel(EquatableArray<AssociationPairModel> Pairs, string? RoleMember, string? RoleTypeName, bool IsTemporal);
