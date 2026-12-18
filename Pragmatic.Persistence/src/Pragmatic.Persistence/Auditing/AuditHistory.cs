using Pragmatic.Identity;
using Pragmatic.Persistence.Query.Results;

namespace Pragmatic.Persistence.Auditing;

/// <summary>
///     The read side of an <c>[Audited]</c> entity's history, the same for every store: a page of a record's member changes, with the values the
///     caller may not see taken out.
/// </summary>
/// <remarks>
///     Called by the generated <c>ReadHistoryAsync</c> of the entity, which passes the members as it declares them. A member whose
///     <see cref="AuditMember.ReadPermission" /> the caller does not hold reads as changed, without values; so does a member the entity no longer
///     declares, since nothing says who may read it.
/// </remarks>
public static class AuditHistory
{
    /// <summary>One page of <paramref name="targetType" /> <paramref name="targetId" />'s history, as the caller may see it.</summary>
    /// <param name="services">The request's services: the store's reader and the caller are resolved from them.</param>
    /// <param name="targetType">The entity's name, as the trail records it.</param>
    /// <param name="targetId">The record's key, as the trail records it.</param>
    /// <param name="members">The members the entity declares, with who may read each one's values.</param>
    /// <param name="query">The member, period and page to read; null reads the first page of everything.</param>
    /// <param name="ct">Cancellation token.</param>
    public static async Task<PagedResult<AuditHistoryEntry>> ReadAsync(
        IServiceProvider services, string targetType, string targetId, IReadOnlyList<AuditMember> members, AuditHistoryQuery? query,
        CancellationToken ct)
    {
        Ensure.Ensure.ThrowIfNull(services);
        Ensure.Ensure.ThrowIfNull(members);
        var reader = services.GetService(typeof(IAuditHistoryReader)) as IAuditHistoryReader
                     ?? throw new InvalidOperationException(
                         "No IAuditHistoryReader is registered: the history is read from the store that keeps the audit trail, registered with it.");
        var caller = services.GetService(typeof(ICurrentUser)) as ICurrentUser;

        var read = await reader.ReadAsync(targetType, targetId, query ?? new AuditHistoryQuery(), ct).ConfigureAwait(false);
        var entries = new List<AuditHistoryEntry>(read.Items.Count);
        foreach (var entry in read.Items)
            entries.Add(CanRead(members, entry.Member, caller) ? entry : entry with { ValuesHidden = true, OldValue = null, NewValue = null });

        return PagedResult<AuditHistoryEntry>.Success(entries, read.TotalCount, read.Page, read.PageSize);
    }

    /// <summary>Whether <paramref name="caller" /> may see <paramref name="member" />'s values.</summary>
    public static bool CanRead(IReadOnlyList<AuditMember> members, string member, ICurrentUser? caller)
    {
        Ensure.Ensure.ThrowIfNull(members);
        foreach (var declared in members)
        {
            if (string.Equals(declared.Name, member, StringComparison.Ordinal))
                return string.IsNullOrEmpty(declared.ReadPermission) || caller?.Authorization.HasPermission(declared.ReadPermission) == true;
        }

        return false;
    }
}
