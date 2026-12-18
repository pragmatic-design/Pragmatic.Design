using Pragmatic.Persistence.DisplayNames;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Query;
using Pragmatic.Persistence.Query.Results;
using Pragmatic.Persistence.Repository;
using Pragmatic.Specification;

namespace Pragmatic.Persistence.Associations;

/// <summary>
///     The read side of an <c>[Associates]</c> entity, the same for every engine: one page of a record's links, each with the record on the other side
///     read through its own repository, so its display name is the current one.
/// </summary>
/// <remarks>
///     <para>
///         Called by the generated <c>ListAssociationsAsync</c> of the association. Both reads go through <see cref="IReadRepository{TEntity}" />
///         under the caller's filters: a link whose other side the caller cannot see (deleted, another tenant's, filtered out) is left out of the
///         page, which is what <see cref="AssociationDelete.Hide" /> promises.
///     </para>
///     <para>
///         The page is cut on the links, before the other sides are read: a page with links left out holds fewer than <c>pageSize</c> records, and
///         <see cref="PagedResult{T}.TotalCount" /> counts the links. The other sides are read one by key each.
///     </para>
/// </remarks>
public static class AssociationListing
{
    /// <summary>One page of the links <paramref name="links" /> selects, seen from <paramref name="side" />.</summary>
    /// <param name="services">The request's services: the repositories are resolved from them.</param>
    /// <param name="links">The links of the record, as the association's <c>AssociationLinksOf</c> selects them.</param>
    /// <param name="side">The side the record is on: the page names the other side of each link.</param>
    /// <param name="page">The page, 1-based.</param>
    /// <param name="pageSize">How many links a page holds.</param>
    /// <param name="ct">Cancellation token.</param>
    public static async Task<PagedResult<AssociatedRecord>> ListAsync<TLink>(
        IServiceProvider services, Specification<TLink> links, AssociationSide side, int page, int pageSize, CancellationToken ct)
        where TLink : class, IAssociation, IEntity
    {
        Ensure.Ensure.ThrowIfNull(services);
        Ensure.Ensure.ThrowIfNull(links);
        var rule = AssociationRules.For(typeof(TLink))
                   ?? throw new InvalidOperationException($"{typeof(TLink).Name} has no association rule registered: is it declared with [Associates]?");

        var read = await Repository<TLink>(services).PageAsync(links, Ordering<TLink>.Unordered, page, pageSize, ct).ConfigureAwait(false);
        var other = side == AssociationSide.Parent ? AssociationSide.Child : AssociationSide.Parent;
        var records = new List<AssociatedRecord>(read.Items.Count);
        foreach (var link in read.Items)
        {
            var (type, id) = other == AssociationSide.Parent ? (link.ParentType, link.ParentId) : (link.ChildType, link.ChildId);
            if (rule.PairOf(link.ParentType, link.ChildType)?.ReaderOf(other) is not { } reader)
                continue; // a pair no longer declared: the save refuses writing one, and the read does not name it
            if (await reader(services, id, ct).ConfigureAwait(false) is not { } record)
                continue; // hidden from the caller
            records.Add(new AssociatedRecord(link.PersistenceId, type, id, (record as IHasDisplayName)?.DisplayName, link.AssociationRole));
        }

        return PagedResult<AssociatedRecord>.Success(records, read.TotalCount, read.Page, read.PageSize);
    }

    /// <summary>Reads a <typeparamref name="T" /> by key under the caller's filters; the reader the generated rule gives each side of a pair.</summary>
    public static async Task<object?> ReadRecordAsync<T>(IServiceProvider services, Guid key, CancellationToken ct) where T : class, IEntity
        => await Repository<T>(services).GetByIdAsync(key, ct).ConfigureAwait(false);

    private static IReadRepository<T> Repository<T>(IServiceProvider services) where T : class, IEntity
        => services.GetService(typeof(IReadRepository<T>)) as IReadRepository<T>
           ?? throw new InvalidOperationException($"No IReadRepository<{typeof(T).Name}> is registered: the association reads each side through its repository.");
}
