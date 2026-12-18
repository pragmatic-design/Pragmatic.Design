using Pragmatic.Persistence.Query.Results;

namespace Pragmatic.Persistence.Auditing;

/// <summary>
///     Reads the history of a record from the store that keeps the audit trail: each member's change with the entry of the write it belongs to.
/// </summary>
/// <remarks>
///     Implemented by each store's trail (EF Core's, the Sql engine's, the documents engine's). It returns the values as stored: what a caller may
///     see of them is <see cref="AuditHistory.ReadAsync" />'s to decide, from the members' declarations.
/// </remarks>
[global::Pragmatic.Composition.Attributes.ProvidedByHost(global::Pragmatic.Composition.Attributes.Lifetime.Scoped)]
public interface IAuditHistoryReader
{
    /// <summary>One page of the changes to <paramref name="targetType" /> <paramref name="targetId" />, newest first.</summary>
    Task<PagedResult<AuditHistoryEntry>> ReadAsync(string targetType, string targetId, AuditHistoryQuery query, CancellationToken ct = default);
}
