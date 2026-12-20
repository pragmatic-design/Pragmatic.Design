using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Persistence.Connections;

namespace Pragmatic.Persistence.EFCore.Connections;

/// <summary>
///     The probe of an EF Core database's read connection for <see cref="ReplicaLagHealthContributor" /> (#1146): it opens the context on the
///     read connection, as a query would (the <see cref="ReadConnectionInterceptor" /> routes an open made while the purpose is Read), and asks
///     the provider for its lag (<see cref="ReplicaLagStatements" />). A provider with no statement is not measurable.
/// </summary>
public static class EfReplicaLag
{
    /// <summary>
    ///     What <paramref name="context" />'s read connection says about its lag; <paramref name="services" /> is the scope the context came
    ///     from, where the host registered the read connections.
    /// </summary>
    public static async Task<ReplicaLag> ProbeAsync(IServiceProvider services, DbContext context, CancellationToken ct = default)
    {
        Ensure.Ensure.ThrowIfNull(services);
        Ensure.Ensure.ThrowIfNull(context);
        var db = context.Database;
        if (services.GetService<ReadConnections>() is not { } connections || connections.ReadOf(db.GetDbConnection()) is null)
            return ReplicaLag.NoReadConnection;

        using var read = ConnectionRouting.Read();
        if (StatementFor(db.ProviderName) is not { } sql)
            return await db.CanConnectAsync(ct).ConfigureAwait(false)
                ? ReplicaLag.NotMeasurable(db.ProviderName ?? "this provider")
                : ReplicaLag.Unreachable;

        await db.OpenConnectionAsync(ct).ConfigureAwait(false);
        try
        {
            var command = db.GetDbConnection().CreateCommand();
            await using (command.ConfigureAwait(false))
            {
                command.CommandText = sql;
                return ReplicaLag.Measured(await command.ExecuteScalarAsync(ct).ConfigureAwait(false) switch
                {
                    null or DBNull => null,
                    var value => Convert.ToDouble(value, CultureInfo.InvariantCulture),
                });
            }
        }
        finally
        {
            await db.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    private static string? StatementFor(string? provider) => provider switch
    {
        "Npgsql.EntityFrameworkCore.PostgreSQL" => ReplicaLagStatements.PostgreSql,
        "Microsoft.EntityFrameworkCore.SqlServer" => ReplicaLagStatements.SqlServer,
        _ => null,
    };
}
