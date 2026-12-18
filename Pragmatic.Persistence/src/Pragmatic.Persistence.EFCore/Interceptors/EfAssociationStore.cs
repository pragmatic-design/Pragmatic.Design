using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Pragmatic.Persistence.Associations;
using Pragmatic.Specification;

namespace Pragmatic.Persistence.EFCore.Interceptors;

/// <summary>
///     The reads <see cref="AssociationWriteJudge" /> makes, through the context being saved: under its query filters, so a record the caller cannot
///     see is not found, and tracking what they return, so a cascaded link is removed in the same save.
/// </summary>
/// <param name="db">The context being saved.</param>
/// <param name="sync">Whether the save is synchronous: every read then completes before it returns.</param>
internal sealed class EfAssociationStore(DbContext db, bool sync) : IAssociationStore
{
    public async ValueTask<object?> FindRecordAsync([DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] Type type, Guid key, CancellationToken ct)
        => sync ? db.Find(type, key) : await db.FindAsync(type, [key], ct).ConfigureAwait(false);

    public async ValueTask<IReadOnlyList<T>> FindAsync<[DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] T>(Specification<T> spec, CancellationToken ct)
        where T : class
    {
        var query = db.Set<T>().Where(spec.ToExpression());
        return sync ? query.ToList() : await query.ToListAsync(ct).ConfigureAwait(false);
    }

    public async ValueTask<bool> ExistsAsync<[DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] T>(Specification<T> spec, CancellationToken ct)
        where T : class
    {
        var query = db.Set<T>().Where(spec.ToExpression());
        return sync ? query.Any() : await query.AnyAsync(ct).ConfigureAwait(false);
    }
}
