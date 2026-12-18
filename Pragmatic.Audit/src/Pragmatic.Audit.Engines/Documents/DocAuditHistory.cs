using Pragmatic.Persistence.Auditing;
using Pragmatic.Persistence.Documents;
using Pragmatic.Persistence.Query.Results;

namespace Pragmatic.Audit.Engines.Documents;

/// <summary>
///     The history of <c>[Audited]</c> entities on the documents engine: read from and redacted in <c>__AuditFieldChanges</c> through the trail's
///     boundary's session, as EF Core's <c>EfAuditHistory</c> does through <c>AuditDbContext</c>.
/// </summary>
public sealed class DocAuditHistory(DocSession session) : IAuditHistoryReader, IAuditHistoryEraser
{
    /// <inheritdoc />
    public async Task<PagedResult<AuditHistoryEntry>> ReadAsync(string targetType, string targetId, AuditHistoryQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var filter = DocSpecifications.ToPredicate(AuditFieldChangeDocumentSpecifications.Of(targetType, targetId, query));
        var (page, size) = query.Paging(AuditStore.MaxHistoryPage);

        var total = await session.Query<AuditFieldChangeDocument>().Matching(filter).CountAsync(ct).ConfigureAwait(false);
        var documents = await session.Query<AuditFieldChangeDocument>().Matching(filter).OrderByDescending(c => c.OccurredAt).ThenBy(c => c.Member)
            .Skip((page - 1) * size).Take(size).ToListAsync(ct).ConfigureAwait(false);
        return PagedResult<AuditHistoryEntry>.Success(documents.ConvertAll(document => AuditStore.HistoryEntry(document)), (int)total, page, size);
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
            var documents = await session.Query<AuditFieldChangeDocument>()
                .Where((c, a) => c.TargetType == a.Type && c.TargetId == a.Id && c.Recorded != AuditFieldChange.Redacted, (Type: targetType, Id: targetId))
                .ToListAsync(ct).ConfigureAwait(false);
            foreach (var document in documents.Where(d => members.Contains(d.Member)))
            {
                document.Recorded = AuditFieldChange.Redacted;
                document.OldValue = null;
                document.NewValue = null;
                await session.ReplaceAsync(document, ct).ConfigureAwait(false);
                redacted++;
            }
        }

        return redacted;
    }
}
