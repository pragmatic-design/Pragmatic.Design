namespace Pragmatic.Persistence.Documents;

/// <summary>
///     A module's phase of a save (the audit log, the outboxes), after the unit of work's own: it reads what the save writes and writes its own
///     documents through the session, in the save's transaction where there is one (MongoDB on a replica set), as <c>ISqlSavePhase</c> adds its
///     rows to the Sql engine's batch.
/// </summary>
public interface IDocSavePhase
{
    ValueTask ApplyAsync(DocSaveContext save, CancellationToken ct);

    /// <summary>
    ///     Judges the save before anything is written: a refusal (thrown) writes nothing, on Cosmos DB too, where the writes are not one
    ///     transaction. <see cref="ApplyAsync" /> runs after the documents are written, which is too late to refuse them.
    /// </summary>
    ValueTask JudgeAsync(DocSaveContext save, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>
    ///     Whether the phase has documents to write even when the save writes no entity. A save with nothing to write returns before its phases,
    ///     unless one of them answers true: then only the phases run, in one transaction where the server has them (#803). An outbox answers
    ///     true while an operation's events are staged; a phase that only follows the entities keeps the default.
    /// </summary>
    bool HasPendingWork => false;

    /// <summary>
    ///     Whether the phase records in an audit trail the writes a <c>[Freezable]</c> bypass let through (<see cref="DocSaveContext.FrozenWriteBypasses" />).
    ///     Without such a phase a save has nowhere to record a bypass, and the bypass is refused.
    /// </summary>
    bool RecordsFrozenWrites => false;
}
