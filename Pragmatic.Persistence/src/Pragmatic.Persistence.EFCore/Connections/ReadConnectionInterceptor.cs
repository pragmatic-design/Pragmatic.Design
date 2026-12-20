using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Pragmatic.Persistence.Connections;

namespace Pragmatic.Persistence.EFCore.Connections;

/// <summary>
///     Opens a connection on its database's read connection when the flow is reading (<see cref="ConnectionRouting.Purpose" /> is
///     <see cref="ConnectionPurpose.Read" />), and on the primary otherwise. A connection already open is not touched, so the reads inside a
///     transaction stay on the connection the transaction began on: the primary, since a write pins it.
/// </summary>
/// <remarks>
///     <para>
///         The connection string is set on every open, not only on a read: a context reuses its connection across operations, and an open after
///         a read must go back to the primary.
///     </para>
///     <para>
///         ⚠️ A database's own tenant routing (<c>TenantConnectionInterceptor</c>) may run before or after this, and either order is right: run
///         after, it replaces the shared database with the tenant's own; run before, the string it set is not a primary declared here, and
///         nothing is changed.
///     </para>
///     <para>
///         A save inside a read is not moved to the primary. A replica refuses it, which says where the write went; a primary under a read-only
///         account refuses it too.
///     </para>
/// </remarks>
public sealed class ReadConnectionInterceptor(ReadConnections connections) : DbConnectionInterceptor
{
    /// <inheritdoc />
    public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        Route(connection);
        return result;
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
        DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        Route(connection);
        return ValueTask.FromResult(result);
    }

    private void Route(DbConnection connection)
    {
        if (connections.ReadOf(connection) is not { } read)
            return;

        connection.ConnectionString = ConnectionRouting.Purpose == ConnectionPurpose.Read ? read : connections.PrimaryOf(connection);
    }
}
