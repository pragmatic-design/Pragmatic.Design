using System.Data;

namespace Pragmatic.Persistence.Sql;

public sealed partial class SqlSession
{
    /// <summary>
    ///     Asks the database for one row (<c>SELECT 1</c>, which every dialect accepts), opening the connection if the application
    ///     handed it closed. Throws what the provider throws when the database does not answer: the host's health check reads that.
    /// </summary>
    /// <remarks>
    ///     A statement and not the connection's state: a pooled connection reads <see cref="ConnectionState.Open" /> after the server
    ///     behind it went away, until something is sent.
    /// </remarks>
    public async Task<bool> PingAsync(CancellationToken ct = default)
    {
        if (Connection.State != ConnectionState.Open)
            await Connection.OpenAsync(ct).ConfigureAwait(false);

        var command = Connection.CreateCommand();
        await using (command.ConfigureAwait(false))
        {
            command.Transaction = Transaction;
            command.CommandText = "SELECT 1";
            await command.ExecuteScalarAsync(ct).ConfigureAwait(false);
        }

        return true;
    }
}
