using Pragmatic.Identity;
using Pragmatic.Persistence.CustomFields;

namespace Pragmatic.Persistence.Documents;

/// <summary>
///     <c>[HasCustomFields]</c> on the documents engine (#1149): what EF Core's <c>CustomFieldInterceptor</c> and the Sql engine's
///     <c>SqlCustomFieldPhase</c> do, as the judging step of the save (<see cref="IDocSavePhase.JudgeAsync" />). It runs before any document is
///     written, so a refusal writes nothing, on Cosmos DB too.
/// </summary>
/// <remarks>
///     Registered by the generated persistence of each boundary with a <c>[HasCustomFields]</c> entity, keyed by the boundary. The definitions are
///     read through the boundary's source (<see cref="CustomFieldSources" />) over the save's scope, under the caller's filters. A value's original
///     is the copy the entry took when the document was read or last saved (<see cref="DocEntry.OriginalCustomFields" />).
/// </remarks>
/// <param name="services">The scope the unit of work was resolved in.</param>
/// <param name="currentUser">Whose write it is: a field's write permission is checked against it.</param>
public sealed class DocCustomFieldPhase(IServiceProvider services, ICurrentUser? currentUser = null) : IDocSavePhase
{
    /// <inheritdoc />
    public ValueTask JudgeAsync(DocSaveContext save, CancellationToken ct)
    {
        Ensure.Ensure.ThrowIfNull(save);
        var writes = save.Entries
            .Where(e => e is { Entity: IHasCustomFields, State: DocEntryState.Added or DocEntryState.Modified })
            .Select(e => new CustomFieldWrite((IHasCustomFields)e.Entity, e.State == DocEntryState.Added, e.OriginalCustomFields ?? new CustomFieldValues()))
            .ToList();
        return CustomFieldSources.JudgeAsync(writes, services, currentUser, ct);
    }

    /// <summary>Nothing after the writes: the values were judged before them.</summary>
    public ValueTask ApplyAsync(DocSaveContext save, CancellationToken ct) => ValueTask.CompletedTask;
}
