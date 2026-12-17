namespace Pragmatic.Persistence.Documents;

/// <summary>What a module's phase sees of the save: the entries written, the session, the save's instant and its author.</summary>
public sealed class DocSaveContext(IReadOnlyList<DocEntry> entries, DocSession session, DateTimeOffset now, string? userId)
{
    /// <summary>The entities the save writes, in their states after the unit of work's phases (a soft delete is a modified entity).</summary>
    public IReadOnlyList<DocEntry> Entries { get; } = entries;

    /// <summary>The session the save writes through: what a phase writes is in the save's transaction where there is one.</summary>
    public DocSession Session { get; } = session;

    public DateTimeOffset Now { get; } = now;

    public string? UserId { get; } = userId;

    /// <summary>The writes to a frozen record the caller's bypass permission let through: each is recorded by the phase that keeps the trail.</summary>
    public IReadOnlyList<global::Pragmatic.Persistence.Freezing.FrozenWriteBypass> FrozenWriteBypasses { get; init; } = [];
}
