using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Pragmatic.Internationalization.Types;
using Pragmatic.Persistence.DisplayNames;
using Pragmatic.Persistence.Entity;

namespace Pragmatic.Persistence.EFCore.DisplayNames;

/// <summary>
///     <c>[HasDisplayName]</c> on EF Core: after the save writes its rows, in the same transaction, the name of each row it inserted or updated is
///     recomputed in the database by the statement the Sql engine runs (<see cref="DisplayNameStatements.Recompute" />), read back
///     (<see cref="DisplayNameStatements.Read" />) and set on the tracked entity as both its current and original value, so the entity carries
///     the name its row has and the next save does not write it again.
/// </summary>
/// <remarks>
///     <para>
///         A save without a transaction gets one, opened in <c>SavingChanges</c> (EF Core then writes inside it) and committed after the names
///         are written; a failed save rolls it back. Registered before the roll-up interceptor, so the transaction is this one's and the
///         roll-ups write inside it.
///     </para>
///     <para>A provider that is not relational (InMemory) has no statements to run: its rows keep the name they were given.</para>
/// </remarks>
/// <param name="services">The scope the context was resolved in: the default language is read there (<see cref="DisplayNameCulture" />).</param>
public sealed class DisplayNameInterceptor(IServiceProvider services) : SaveChangesInterceptor
{
    private static readonly ConditionalWeakTable<DbContext, Pending> s_pending = new();

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } context && Collect(context) is { } pending)
        {
            if (context.Database.CurrentTransaction is null)
                pending.Owned = context.Database.BeginTransaction();
            s_pending.AddOrUpdate(context, pending);
        }

        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context && Collect(context) is { } pending)
        {
            if (context.Database.CurrentTransaction is null)
                pending.Owned = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            s_pending.AddOrUpdate(context, pending);
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (eventData.Context is { } context && s_pending.TryGetValue(context, out var pending))
        {
            s_pending.Remove(context);
            try
            {
                foreach (var (row, statements) in pending.Rows)
                {
                    var key = ((IEntity)row).PersistenceId;
                    context.Database.ExecuteSqlRaw(EfDisplayNameSql.Raw(statements.Recompute), key);
                    var json = context.Database.SqlQueryRaw<string>(EfDisplayNameSql.Raw(statements.Read), key).AsEnumerable().FirstOrDefault();
                    Settle(context, row, json);
                }

                pending.Owned?.Commit();
            }
            finally
            {
                // Disposed uncommitted when a name could not be written: the rows of the save roll back with it.
                pending.Owned?.Dispose();
            }
        }

        return base.SavedChanges(eventData, result);
    }

    /// <inheritdoc />
    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context && s_pending.TryGetValue(context, out var pending))
        {
            s_pending.Remove(context);
            try
            {
                foreach (var (row, statements) in pending.Rows)
                {
                    var key = ((IEntity)row).PersistenceId;
                    await context.Database.ExecuteSqlRawAsync(EfDisplayNameSql.Raw(statements.Recompute), [(object)key], cancellationToken).ConfigureAwait(false);
                    var json = await context.Database.SqlQueryRaw<string>(EfDisplayNameSql.Raw(statements.Read), key)
                        .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
                    Settle(context, row, json);
                }

                if (pending.Owned is { } owned)
                    await owned.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                // Disposed uncommitted when a name could not be written: the rows of the save roll back with it.
                if (pending.Owned is { } owned)
                    await owned.DisposeAsync().ConfigureAwait(false);
            }
        }

        return await base.SavedChangesAsync(eventData, result, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (eventData.Context is { } context && s_pending.TryGetValue(context, out var pending))
        {
            s_pending.Remove(context);
            pending.Owned?.Rollback();
            pending.Owned?.Dispose();
        }

        base.SaveChangesFailed(eventData);
    }

    /// <inheritdoc />
    public override async Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context && s_pending.TryGetValue(context, out var pending))
        {
            s_pending.Remove(context);
            if (pending.Owned is { } owned)
            {
                await owned.RollbackAsync(cancellationToken).ConfigureAwait(false);
                await owned.DisposeAsync().ConfigureAwait(false);
            }
        }

        await base.SaveChangesFailedAsync(eventData, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The rows the save will write whose name the database composes, with their statements; null when there is none.</summary>
    private Pending? Collect(DbContext context)
    {
        if (EfDisplayNameSql.DialectOf(context.Database.ProviderName) is not { } dialect)
            return null;
        Pending? pending = null;
        string? culture = null;
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry is not { Entity: IHasDisplayName and IEntity, State: EntityState.Added or EntityState.Modified }
                || DisplayNameRegistry.Of(entry.Entity.GetType()) is not { } entity)
                continue;
            culture ??= DisplayNameCulture.Of(services);
            (pending ??= new Pending()).Rows.Add((entry.Entity, entity.In(dialect, culture)));
        }

        return pending;
    }

    private static void Settle(DbContext context, object row, string? json)
    {
        var name = json is null ? new LocalizedString() : LocalizedString.FromJson(json);
        var property = context.Entry(row).Property(nameof(IHasDisplayName.DisplayName));
        property.CurrentValue = name;
        property.OriginalValue = name;
    }

    private sealed class Pending
    {
        public List<(object Row, DisplayNameStatements Statements)> Rows { get; } = [];

        public IDbContextTransaction? Owned { get; set; }
    }
}
