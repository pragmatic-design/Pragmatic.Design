using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Pragmatic.Identity;
using Pragmatic.Persistence.CustomFields;

namespace Pragmatic.Persistence.EFCore.Interceptors;

/// <summary>
///     <c>[HasCustomFields]</c> on EF Core: refuses a save whose custom field values break their definitions (<see cref="CustomFieldWriteJudge" />),
///     before anything is written. Every write path goes through the save, so none of them can skip the check.
/// </summary>
/// <remarks>
///     <para>
///         The definitions and option sets are read through the boundary's source (<see cref="CustomFieldSources" />) over
///         <paramref name="services" />, the scope the context was made in: the reads carry the caller's tenant.
///     </para>
///     <para>
///         The original values are the change tracker's snapshot (<c>CustomFieldValuesComparer</c> keeps one by content), so a value set on the
///         tracked instance is judged as a change. A synchronous save waits for the reads: EF Core's synchronous path has no other way to run
///         them, and the context it runs on has no synchronization context to deadlock on.
///     </para>
/// </remarks>
/// <param name="services">The scope the context was resolved in.</param>
/// <param name="currentUser">Whose write it is: a field's write permission is checked against it.</param>
public sealed class CustomFieldInterceptor(IServiceProvider services, ICurrentUser? currentUser = null) : SaveChangesInterceptor
{
    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        JudgeAsync(eventData, CancellationToken.None).AsTask().GetAwaiter().GetResult();
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await JudgeAsync(eventData, cancellationToken).ConfigureAwait(false);
        return await base.SavingChangesAsync(eventData, result, cancellationToken).ConfigureAwait(false);
    }

    private ValueTask JudgeAsync(DbContextEventData eventData, CancellationToken ct)
    {
        if (eventData.Context is null)
            return ValueTask.CompletedTask;

        // A snapshot: reading the definitions tracks their rows, and the tracker cannot change under an enumeration.
        var writes = SaveEntries.All(eventData)
            .Where(e => e is { Entity: IHasCustomFields, State: EntityState.Added or EntityState.Modified })
            .Select(Describe)
            .ToList();
        return CustomFieldSources.JudgeAsync(writes, services, currentUser, ct);
    }

    private static CustomFieldWrite Describe(EntityEntry entry)
    {
        var entity = (IHasCustomFields)entry.Entity;
        if (entry.State == EntityState.Added)
            return new CustomFieldWrite(entity, Added: true, new CustomFieldValues());

        var original = entry.Property(nameof(IHasCustomFields.CustomFields)).OriginalValue as CustomFieldValues;
        return new CustomFieldWrite(entity, Added: false, original ?? new CustomFieldValues());
    }
}
