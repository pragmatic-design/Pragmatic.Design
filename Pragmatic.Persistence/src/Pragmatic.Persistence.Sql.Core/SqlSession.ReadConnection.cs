using System.Data.Common;

namespace Pragmatic.Persistence.Sql;

/// <summary>
///     The connection a session's reads use when it has one (#1146): a replica, or the primary under a read-only account. A query started
///     outside a transaction while <see cref="ReadsOnReadConnection" /> answers true runs on it, through a second session that keeps its own
///     prepared commands; everything else runs on <see cref="Connection" />.
/// </summary>
/// <remarks>
///     <para>
///         The choice is made where the query starts (<see cref="Query{T}" />, <see cref="Sql{T}" />, <see cref="Function{T}" />,
///         <see cref="Batch" />): the query keeps the session it started on, its includes and its pages with it.
///     </para>
///     <para>
///         Inside a transaction every read is on <see cref="Connection" />, whatever the route says: it must see what the transaction wrote.
///     </para>
/// </remarks>
public sealed partial class SqlSession
{
    private SqlSession? _readSide;

    /// <summary>
    ///     Opens the connection reads use, the first time one needs it; null: reads use <see cref="Connection" />. The connection is the
    ///     session's to dispose, as <see cref="Connection" /> is.
    /// </summary>
    public Func<DbConnection>? ReadConnection { get; init; }

    /// <summary>
    ///     Whether a read started now goes to <see cref="ReadConnection" />: the application's route (Pragmatic.Persistence.Sql's
    ///     <c>SqlReadRouting.ReadsOnReadConnection</c> follows <c>ConnectionRouting</c>). Null: never.
    /// </summary>
    public Func<bool>? ReadsOnReadConnection { get; init; }

    /// <summary>The session a read started now runs on: the read side when the route says so and no transaction is open, this one otherwise.</summary>
    internal SqlSession Reading
        => ReadConnection is not null && Transaction is null && ReadsOnReadConnection?.Invoke() == true ? ReadSide : this;

    // Same settings, its own connection and commands: a command prepared on one connection does not run on another.
    private SqlSession ReadSide => _readSide ??= new SqlSession(ReadConnection!(), Dialect)
    {
        Schema = Schema,
        Tenant = Tenant,
        Filters = Filters,
        ConfigureCommand = ConfigureCommand,
        Hooks = Hooks,
        AnnotateStatements = AnnotateStatements,
        CommandTimeout = CommandTimeout,
    };

    private void DisposeReadSide() => _readSide?.Dispose();

    private ValueTask DisposeReadSideAsync() => _readSide?.DisposeAsync() ?? ValueTask.CompletedTask;
}
