using Pragmatic.Persistence.Documents.Mongo;

namespace Pragmatic.Persistence.Documents;

/// <summary>
///     The client a session's reads use when it has one (#1146), on MongoDB: a client whose settings read from a secondary, or one signed in
///     as a read-only user. A query started outside a transaction while <see cref="ReadsOnReadConnection" /> answers true runs on it; everything
///     else on <see cref="Mongo" />.
/// </summary>
/// <remarks>
///     The choice is made where the query starts (<see cref="Query{T}" />): the query keeps the session it started on, its navigation reads with
///     it. Inside a transaction every read is on <see cref="Mongo" />: it must see what the transaction wrote.
/// </remarks>
public sealed partial class DocSession
{
    private DocSession? _readSide;

    /// <summary>The MongoDB client reads use; null: reads use <see cref="Mongo" />. Not the session's to dispose: a client is the application's.</summary>
    public MongoClient? ReadClient { get; init; }

    /// <summary>The database the read client reads, when its name differs from <see cref="Database" />; null: the same name.</summary>
    public string? ReadDatabase { get; init; }

    /// <summary>
    ///     Whether a read started now goes to <see cref="ReadClient" />: the application's route (Pragmatic.Persistence.Documents'
    ///     <c>DocReadRouting.ReadsOnReadConnection</c> follows <c>ConnectionRouting</c>). Null: never.
    /// </summary>
    public Func<bool>? ReadsOnReadConnection { get; init; }

    /// <summary>The session a read started now runs on: the read side when the route says so and no transaction is open, this one otherwise.</summary>
    internal DocSession Reading
        => ReadClient is not null && Transaction is null && ReadsOnReadConnection?.Invoke() == true ? ReadSide : this;

    private DocSession ReadSide => _readSide ??= new DocSession(ReadClient!, ReadDatabase ?? Database) { Filters = Filters };
}
