namespace Pragmatic.Persistence.Connections;

/// <summary>
///     What a probe of a database's read connection found (#1146): no read connection set, a read connection whose lag the database cannot
///     say, or the lag it said (null: the replica has replayed nothing yet). What <see cref="ReplicaLagHealthContributor" /> reports.
/// </summary>
public readonly record struct ReplicaLag
{
    private ReplicaLag(bool hasReadConnection, double? seconds, string? notMeasurableOn, bool answered = true)
    {
        HasReadConnection = hasReadConnection;
        Seconds = seconds;
        NotMeasurableOn = notMeasurableOn;
        Answered = answered;
    }

    /// <summary>The database has no read connection set: its reads use the primary.</summary>
    public static ReplicaLag NoReadConnection { get; } = new(false, null, null);

    /// <summary>The read connection is set and did not answer (a probe that failed with an exception is reported the same way).</summary>
    public static ReplicaLag Unreachable { get; } = new(true, null, null, answered: false);

    /// <summary>The read connection answered, on a database that does not say its lag (<paramref name="database" /> names it, e.g. MongoDB).</summary>
    public static ReplicaLag NotMeasurable(string database) => new(true, null, database);

    /// <summary>The read connection's lag in seconds: 0 on a database that is no replica; null when the replica has replayed nothing yet.</summary>
    public static ReplicaLag Measured(double? seconds) => new(true, seconds, null);

    /// <summary>False when the read connection did not answer.</summary>
    public bool Answered { get; }

    /// <summary>False when the database's reads use its primary.</summary>
    public bool HasReadConnection { get; }

    /// <summary>The lag in seconds, when it was measured and the replica had replayed something.</summary>
    public double? Seconds { get; }

    /// <summary>The database the lag is not measurable on; null when it was measured.</summary>
    public string? NotMeasurableOn { get; }
}
