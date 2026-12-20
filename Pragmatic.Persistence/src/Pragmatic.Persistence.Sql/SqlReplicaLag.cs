using System.Data;
using System.Globalization;
using Pragmatic.Persistence.Connections;

namespace Pragmatic.Persistence.Sql;

/// <summary>
///     The probe of a Sql engine database's read connection for <see cref="ReplicaLagHealthContributor" /> (#1146): it opens the session's
///     <see cref="SqlSession.ReadConnection" />, as a query would, and asks it for its lag (<see cref="ReplicaLagStatements" />, by dialect).
///     A dialect with no statement is not measurable.
/// </summary>
public static class SqlReplicaLag
{
    /// <summary>What <paramref name="session" />'s read connection says about its lag.</summary>
    public static async Task<ReplicaLag> ProbeAsync(SqlSession session, CancellationToken ct = default)
    {
        Ensure.Ensure.ThrowIfNull(session);
        if (session.ReadConnection is not { } open)
            return ReplicaLag.NoReadConnection;

        var connection = open();
        await using (connection.ConfigureAwait(false))
        {
            if (connection.State != ConnectionState.Open)
                await connection.OpenAsync(ct).ConfigureAwait(false);
            var command = connection.CreateCommand();
            await using (command.ConfigureAwait(false))
            {
                var statement = session.Dialect switch
                {
                    SqlDialect.PostgreSql => ReplicaLagStatements.PostgreSql,
                    SqlDialect.SqlServer => ReplicaLagStatements.SqlServer,
                    _ => null,
                };
                command.CommandText = statement ?? "SELECT 1" + (session.Dialect == SqlDialect.Oracle ? " FROM DUAL" : "");
                var value = await command.ExecuteScalarAsync(ct).ConfigureAwait(false);
                if (statement is null)
                    return ReplicaLag.NotMeasurable(session.Dialect.ToString());
                return ReplicaLag.Measured(value is null or DBNull ? null : Convert.ToDouble(value, CultureInfo.InvariantCulture));
            }
        }
    }
}
