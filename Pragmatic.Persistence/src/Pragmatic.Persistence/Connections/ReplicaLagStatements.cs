namespace Pragmatic.Persistence.Connections;

/// <summary>
///     How far behind its primary a read connection is, in seconds, on the two databases whose replicas say it (#1146). Each answers 0 on a
///     database that is not a replica (the primary under a read-only account) and null when the replica cannot tell yet. One copy for every
///     engine: EF Core picks one by provider, the Sql engine by dialect.
/// </summary>
public static class ReplicaLagStatements
{
    /// <summary>A standby replays the primary's WAL: the time since the last transaction it replayed. Not in recovery: the primary itself.</summary>
    public const string PostgreSql =
        "SELECT CASE WHEN pg_is_in_recovery() THEN EXTRACT(EPOCH FROM now() - pg_last_xact_replay_timestamp())::float8 ELSE 0 END";

    /// <summary>A readable secondary of an availability group reports its own lag; outside a group there is no row, and the database is no replica.</summary>
    public const string SqlServer =
        "SELECT COALESCE((SELECT TOP 1 CAST(secondary_lag_seconds AS float) FROM sys.dm_hadr_database_replica_states " +
        "WHERE is_local = 1 AND database_id = DB_ID()), 0)";
}
