using Microsoft.EntityFrameworkCore;
using Pragmatic.Audit;
using Pragmatic.Audit.EFCore;
using Pragmatic.Persistence.Auditing;
using Pragmatic.Persistence.Query.Results;

namespace Pragmatic.Persistence.EFCore.Auditing;

/// <summary>
///     The history of <c>[Audited]</c> entities kept by EF Core's trail: read from and redacted in <c>__AuditFieldChanges</c> through
///     <see cref="AuditDbContext" />, the context the trail is read from.
/// </summary>
public sealed class EfAuditHistory(AuditDbContext db) : IAuditHistoryReader, IAuditHistoryEraser
{
    /// <summary>Upper bound on a page, so a read cannot pull a record's whole history into memory.</summary>
    private const int MaxPageSize = 500;

    /// <inheritdoc />
    public async Task<PagedResult<AuditHistoryEntry>> ReadAsync(string targetType, string targetId, AuditHistoryQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var changes = db.FieldChanges.AsNoTracking().Where(c => c.TargetType == targetType && c.TargetId == targetId);
        if (query.Member is { Length: > 0 } member)
            changes = changes.Where(c => c.Member == member);
        if (query.From is { } from)
            changes = changes.Where(c => c.OccurredAt >= from);
        if (query.Until is { } until)
            changes = changes.Where(c => c.OccurredAt < until);

        var (page, size) = query.Paging(MaxPageSize);
        var total = await changes.CountAsync(ct).ConfigureAwait(false);
        var rows = await changes.OrderByDescending(c => c.OccurredAt).ThenBy(c => c.Member)
            .Skip((page - 1) * size).Take(size).ToListAsync(ct).ConfigureAwait(false);
        return PagedResult<AuditHistoryEntry>.Success(rows.ConvertAll(Entry), total, page, size);
    }

    /// <inheritdoc />
    public async Task<int> RedactAsync(
        string targetType, IReadOnlyCollection<string> targetIds, IReadOnlyCollection<string> members, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(targetIds);
        ArgumentNullException.ThrowIfNull(members);
        if (targetIds.Count == 0 || members.Count == 0)
            return 0;

        var ids = targetIds.ToList();
        var names = members.ToList();
        var rows = await db.FieldChanges
            .Where(c => c.TargetType == targetType && ids.Contains(c.TargetId) && names.Contains(c.Member) && c.Recorded != AuditFieldChange.Redacted)
            .ToListAsync(ct).ConfigureAwait(false);
        foreach (var row in rows)
            row.Redact();
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return rows.Count;
    }

    private static AuditHistoryEntry Entry(AuditFieldChange row) => new(
        row.OccurredAt, row.Operation, row.ActorRef, row.OnBehalfOfRef, row.Member, (AuditRecorded)row.Recorded, false, row.OldValue, row.NewValue);
}
