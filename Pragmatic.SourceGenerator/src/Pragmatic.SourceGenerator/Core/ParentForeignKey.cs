using Microsoft.CodeAnalysis;

namespace Pragmatic.SourceGenerator.Core;

/// <summary>
///     A foreign key an entity holds to the entity it belongs to, read from the relation declarations of either side.
/// </summary>
/// <param name="Name">The key member, generated or hand-written.</param>
/// <param name="IsNullable">Whether the key may be empty: an optional relation.</param>
/// <param name="Parent">The entity the key points at.</param>
/// <param name="PrincipalKey">The parent's member the key holds: its logic key for a <c>ToLogicKey</c> relation, null for the technical key.</param>
internal sealed record ParentForeignKey(string Name, bool IsNullable, INamedTypeSymbol Parent, string? PrincipalKey);
