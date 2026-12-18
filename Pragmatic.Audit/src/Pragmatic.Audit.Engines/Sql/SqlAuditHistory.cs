using Pragmatic.Persistence.Auditing;
using Pragmatic.Persistence.Query.Results;
using Pragmatic.Persistence.Sql;

namespace Pragmatic.Audit.Engines.Sql;

/// <summary>
///     The history of <c>[Audited]</c> entities on the Sql engine: read from and redacted in <c>__AuditFieldChanges</c> through the trail's
///     boundary's session, as EF Core's <c>EfAuditHistory</c> does through <c>AuditDbContext</c>.
/// </summary>
public sealed class SqlAuditHistory(SqlSession session) : IAuditHistoryReader, IAuditHistoryEraser
{
    /// <inheritdoc />
    public async Task<PagedResult<AuditHistoryEntry>> ReadAsync(string targetType, string targetId, AuditHistoryQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var filter = SqlSpecifications.ToPredicate(AuditFieldChangeRowSpecifications.Of(targetType, targetId, query));
        var (page, size) = query.Paging(AuditStore.MaxHistoryPage);

        var total = await session.Query<AuditFieldChangeRow>().Matching(filter).CountAsync(ct).ConfigureAwait(false);
        var rows = await session.Query<AuditFieldChangeRow>().Matching(filter).OrderByDescending(c => c.OccurredAt).ThenBy(c => c.Member)
            .Skip((page - 1) * size).Take(size).ToListAsync(ct).ConfigureAwait(false);
        return PagedResult<AuditHistoryEntry>.Success(rows.ConvertAll<AuditHistoryEntry>(row => AuditStore.HistoryEntry(row)), (int)total, page, size);
    }

    /// <inheritdoc />
    public async Task<int> RedactAsync(
        string targetType, IReadOnlyCollection<string> targetIds, IReadOnlyCollection<string> members, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(targetIds);
        ArgumentNullException.ThrowIfNull(members);
        var redacted = 0;
        foreach (var targetId in targetIds)
        {
            var rows = await session.Query<AuditFieldChangeRow>()
                .Where((c, a) => c.TargetType == a.Type && c.TargetId == a.Id && c.Recorded != AuditFieldChange.Redacted, (Type: targetType, Id: targetId))
                .ToListAsync(ct).ConfigureAwait(false);
            foreach (var row in rows.Where(r => members.Contains(r.Member)))
            {
                row.Recorded = AuditFieldChange.Redacted;
                row.OldValue = null;
                row.NewValue = null;
                await session.UpdateAsync(row, ct).ConfigureAwait(false);
                redacted++;
            }
        }

        return redacted;
    }
}
