namespace Pragmatic.SourceGenerator.Features.Persistence.Models;

/// <summary>A member an <c>[Audited]</c> entity's history records (#1137), as its <c>[AuditHistory]</c> and <c>[PersonalData]</c> declare it.</summary>
/// <param name="Name">The member, as the entity declares it.</param>
/// <param name="Value">The <c>AuditValue</c> it is recorded with: 0 in full, 1 only that it changed. A member left out is not listed.</param>
/// <param name="ReadPermission">The permission that reads its values; null when every reader of the history may.</param>
/// <param name="PersonalData">Whether it is <c>[PersonalData]</c>: an erasure of its subject redacts its values.</param>
internal sealed record AuditMemberModel(string Name, int Value, string? ReadPermission, bool PersonalData);
