using Pragmatic.Persistence.Entity;

namespace Pragmatic.Persistence.Auditing;

/// <summary>One member the history of an <c>[Audited]</c> entity records, as the generator describes it.</summary>
/// <param name="Name">The member's name.</param>
/// <param name="Value">What the history keeps of its change: <see cref="AuditValue.Full" /> or <see cref="AuditValue.ChangedOnly" />.</param>
/// <param name="ReadPermission">The permission a reader needs to see its values; null when none is asked.</param>
/// <param name="PersonalData">Whether the member is marked <c>[PersonalData]</c>: an erasure of its subject replaces its values in the history.</param>
public sealed record AuditMember(string Name, AuditValue Value, string? ReadPermission, bool PersonalData);
