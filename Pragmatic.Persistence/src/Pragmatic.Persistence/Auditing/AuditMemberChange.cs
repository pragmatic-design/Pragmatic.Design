namespace Pragmatic.Persistence.Auditing;

/// <summary>One member's change in one write of an <c>[Audited]</c> entity, as the history records it.</summary>
/// <param name="Member">The member's name.</param>
/// <param name="Recorded">What the history holds of it.</param>
/// <param name="PersonalData">Whether the member is personal data: an erasure of its subject redacts it.</param>
/// <param name="OldValue">The value before, in its invariant text; null when there was none, or when <paramref name="Recorded" /> keeps no value.</param>
/// <param name="NewValue">The value after, in its invariant text; null when there is none, or when <paramref name="Recorded" /> keeps no value.</param>
public sealed record AuditMemberChange(string Member, AuditRecorded Recorded, bool PersonalData, string? OldValue, string? NewValue);
