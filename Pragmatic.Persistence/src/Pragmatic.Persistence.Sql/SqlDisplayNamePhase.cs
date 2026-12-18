using Pragmatic.Internationalization.Types;
using Pragmatic.Persistence.DisplayNames;

namespace Pragmatic.Persistence.Sql;

/// <summary>
///     <c>[HasDisplayName]</c> on the Sql engine: after the writes of the save, in the same batch and transaction, the name of each row it
///     inserted or updated is recomputed in the database (<see cref="DisplayNameStatements.Recompute" />) and read back into the entity
///     (<see cref="DisplayNameStatements.Read" />), so the entity the caller holds carries the name the row has.
/// </summary>
/// <remarks>
///     Registered by the generated persistence of each boundary with a <c>[HasDisplayName]</c> entity, keyed by the boundary. A row of a type
///     with no registered statements (<see cref="DisplayNameRegistry" />) is left alone. The default language is the scope's
///     (<see cref="DisplayNameCulture" />).
/// </remarks>
/// <param name="services">The scope the unit of work was resolved in.</param>
public sealed class SqlDisplayNamePhase(IServiceProvider services) : ISqlSavePhase
{
    /// <inheritdoc />
    public ValueTask ApplyAsync(SqlSaveContext save, CancellationToken ct)
    {
        Ensure.Ensure.ThrowIfNull(save);
        string? culture = null;
        foreach (var entry in save.Entries)
        {
            if (entry is not { Entity: IHasDisplayName named, State: SqlEntryState.Added or SqlEntryState.Modified }
                || DisplayNameRegistry.Of(named.GetType()) is not { } entity)
                continue;
            culture ??= DisplayNameCulture.Of(services);
            var language = culture;
            save.Batch.Keyed(named, dialect => entity.In(dialect.ToString(), language).Recompute);
            save.Batch.Keyed(named, dialect => entity.In(dialect.ToString(), language).Read,
                (reader, _) => named.DisplayName = reader.IsDBNull(0) ? new LocalizedString() : LocalizedString.FromJson(reader.GetString(0)));
        }

        return ValueTask.CompletedTask;
    }
}
