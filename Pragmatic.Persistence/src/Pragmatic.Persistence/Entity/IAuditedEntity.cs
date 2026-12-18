using Pragmatic.Persistence.Auditing;

namespace Pragmatic.Persistence.Entity;

/// <summary>
///     Implemented by entities decorated with <c>[Audited]</c>. The <c>AuditLogInterceptor</c> and the engines' audit phases write an append-only
///     audit record (who/what/when + correlation id) on every insert/update/delete, in the same transaction as the change, and the history of the
///     members it describes, field by field.
/// </summary>
/// <remarks>
///     The source generator implements both members, explicitly, from the members the entity declares (<see cref="AuditHistoryAttribute" />): the
///     list is emitted, not read by reflection. An entity that implements the interface by hand records no member.
/// </remarks>
public interface IAuditedEntity
{
    /// <summary>The members the history records, in the order <see cref="AuditValues" /> returns their values.</summary>
    IReadOnlyList<AuditMember> AuditMembers => [];

    /// <summary>The current value of each of <see cref="AuditMembers" />, in the same order.</summary>
    object?[] AuditValues() => [];
}
