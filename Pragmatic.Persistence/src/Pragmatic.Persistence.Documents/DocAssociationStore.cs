using System.Diagnostics.CodeAnalysis;
using Pragmatic.Persistence.Associations;
using Pragmatic.Specification;

namespace Pragmatic.Persistence.Documents;

/// <summary>The reads <see cref="AssociationWriteJudge" /> makes on the documents engine, through the unit of work being saved.</summary>
internal sealed class DocAssociationStore(DocUnitOfWork unitOfWork) : IAssociationStore
{
    public ValueTask<object?> FindRecordAsync([DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] Type type, Guid key, CancellationToken ct)
        => unitOfWork.AssociationSideAsync(type, key, ct);

    public async ValueTask<IReadOnlyList<T>> FindAsync<[DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] T>(Specification<T> spec, CancellationToken ct)
        where T : class
        => await DocSpecificationReaders.ReadAsync(unitOfWork, spec, ct).ConfigureAwait(false);

    public async ValueTask<bool> ExistsAsync<[DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] T>(Specification<T> spec, CancellationToken ct)
        where T : class
        => (await DocSpecificationReaders.ReadAsync(unitOfWork, spec, ct).ConfigureAwait(false)).Count > 0;
}
