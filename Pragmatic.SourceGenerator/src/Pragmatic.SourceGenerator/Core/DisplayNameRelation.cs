using Microsoft.CodeAnalysis;

namespace Pragmatic.SourceGenerator.Core;

/// <summary>
///     A direct relation a display name token may read through: the parent a many-to-one points at, or the children of a one-to-many. An
///     analysis value: it carries a symbol, so it never flows through the incremental pipeline.
/// </summary>
/// <param name="Navigation">The navigation's name, the token's first segment (<c>Category</c>, <c>RoomTypes</c>).</param>
/// <param name="IsChildren">True for the children of a one-to-many; false for the parent of a many-to-one.</param>
/// <param name="Target">The parent's or the children's entity.</param>
/// <param name="ForeignKey">The record's member pointing at the parent, or the children's member pointing at the record.</param>
/// <param name="PrincipalKey">The parent's member the foreign key points at when it is not the key (<c>ToLogicKey</c>); null for the key.</param>
internal sealed record DisplayNameRelation(string Navigation, bool IsChildren, INamedTypeSymbol Target, string ForeignKey, string? PrincipalKey);
