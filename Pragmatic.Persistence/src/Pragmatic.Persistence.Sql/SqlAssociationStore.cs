using System.Diagnostics.CodeAnalysis;
using Pragmatic.Persistence.Associations;
using Pragmatic.Specification;

namespace Pragmatic.Persistence.Sql;

/// <summary>The reads <see cref="AssociationWriteJudge" /> makes on the Sql engine, through the unit of work being saved.</summary>
internal sealed class SqlAssociationStore(SqlUnitOfWork unitOfWork) : IAssociationStore
{
    public ValueTask<object?> FindRecordAsync([DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] Type type, Guid key, CancellationToken ct)
        => unitOfWork.AssociationSideAsync(type, key, ct);

    public async ValueTask<IReadOnlyList<T>> FindAsync<[DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] T>(Specification<T> spec, CancellationToken ct)
        where T : class
        => await SqlSpecificationReaders.ReadAsync(unitOfWork, spec, ct).ConfigureAwait(false);

    public async ValueTask<bool> ExistsAsync<[DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] T>(Specification<T> spec, CancellationToken ct)
        where T : class
        => (await SqlSpecificationReaders.ReadAsync(unitOfWork, spec, ct).ConfigureAwait(false)).Count > 0;
}
