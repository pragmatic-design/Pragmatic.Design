using Pragmatic.Identity;
using Pragmatic.Persistence.CustomFields;

namespace Pragmatic.Persistence.Sql;

/// <summary>
///     <c>[HasCustomFields]</c> on the Sql engine: what EF Core's <c>CustomFieldInterceptor</c> does, as a phase of the save. It runs before the
///     batch is executed, so a refusal writes nothing.
/// </summary>
/// <remarks>
///     Registered by the generated persistence of each boundary with a <c>[HasCustomFields]</c> entity, keyed by the boundary. The definitions are
///     read through the boundary's source (<see cref="CustomFieldSources" />) over the save's scope, under the caller's filters. A value's original
///     is the copy the entry took when the row was read or last saved (<see cref="SqlEntry.OriginalCustomFields" />).
/// </remarks>
/// <param name="services">The scope the unit of work was resolved in.</param>
/// <param name="currentUser">Whose write it is: a field's write permission is checked against it.</param>
public sealed class SqlCustomFieldPhase(IServiceProvider services, ICurrentUser? currentUser = null) : ISqlSavePhase
{
    /// <inheritdoc />
    public ValueTask ApplyAsync(SqlSaveContext save, CancellationToken ct)
    {
        Ensure.Ensure.ThrowIfNull(save);
        var writes = save.Entries
            .Where(e => e is { Entity: IHasCustomFields, State: SqlEntryState.Added or SqlEntryState.Modified })
            .Select(e => new CustomFieldWrite((IHasCustomFields)e.Entity, e.State == SqlEntryState.Added, e.OriginalCustomFields ?? new CustomFieldValues()))
            .ToList();
        return CustomFieldSources.JudgeAsync(writes, services, currentUser, ct);
    }
}
