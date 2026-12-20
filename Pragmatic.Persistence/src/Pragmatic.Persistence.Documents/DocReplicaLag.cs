using Pragmatic.Persistence.Connections;

namespace Pragmatic.Persistence.Documents;

/// <summary>
///     The probe of a documents database's read client for <see cref="ReplicaLagHealthContributor" /> (#1146): it pings the database through
///     <see cref="DocSession.ReadClient" />. MongoDB does not say a secondary's lag to a ping, so the lag is reported not measurable; what the
///     check proves is that the read client answers.
/// </summary>
public static class DocReplicaLag
{
    /// <summary>What <paramref name="session" />'s read client answers.</summary>
    public static async Task<ReplicaLag> ProbeAsync(DocSession session, CancellationToken ct = default)
    {
        Ensure.Ensure.ThrowIfNull(session);
        if (session.ReadClient is not { } client)
            return ReplicaLag.NoReadConnection;

        return await new DocSession(client, session.ReadDatabase ?? session.Database).PingAsync(ct).ConfigureAwait(false)
            ? ReplicaLag.NotMeasurable("MongoDB")
            : ReplicaLag.Unreachable;
    }
}
