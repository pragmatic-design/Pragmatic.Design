using Microsoft.Data.Sqlite;
using Pragmatic.Persistence.Workload;
using Xunit;

namespace Pragmatic.Persistence.Sql.Core.Tests;

/// <summary>
///     A session's read connection (#1146): which connection a query starts on, as the route and the transaction decide. No row is read —
///     the query's <see cref="SqlQuery{T}.Session" /> says where it would run.
/// </summary>
public sealed class ReadConnectionTests
{
    private sealed class Route
    {
        public bool Reads { get; set; }
    }

    private static SqlSession Session(Route route, List<SqliteConnection> opened)
    {
        var primary = new SqliteConnection("Data Source=:memory:");
        primary.Open();
        return new SqlSession(primary, SqlDialect.Sqlite)
        {
            ReadConnection = () =>
            {
                var read = new SqliteConnection("Data Source=:memory:");
                read.Open();
                opened.Add(read);
                return read;
            },
            ReadsOnReadConnection = () => route.Reads,
        };
    }

    [Fact]
    public void A_read_starts_on_the_read_connection_and_a_write_route_on_the_primary()
    {
        var route = new Route { Reads = true };
        var opened = new List<SqliteConnection>();
        using var session = Session(route, opened);

        var read = session.Query<Order>().Session;
        Assert.NotSame(session, read);
        Assert.Same(opened.Single(), read.Connection);
        Assert.Same(read, session.Query<Order>().Session); // one read side per session: its prepared commands are kept

        route.Reads = false;
        Assert.Same(session, session.Query<Order>().Session);
    }

    [Fact]
    public void Inside_a_transaction_a_read_stays_on_the_primary()
    {
        var route = new Route { Reads = true };
        var opened = new List<SqliteConnection>();
        using var session = Session(route, opened);

        using (session.BeginTransaction())
            Assert.Same(session, session.Query<Order>().Session);

        Assert.Empty(opened);
        Assert.NotSame(session, session.Query<Order>().Session); // the control: out of the transaction, the read side
    }

    [Fact]
    public void Without_a_read_connection_every_read_is_on_the_primary()
    {
        var primary = new SqliteConnection("Data Source=:memory:");
        primary.Open();
        using var session = new SqlSession(primary, SqlDialect.Sqlite) { ReadsOnReadConnection = () => true };

        Assert.Same(session, session.Query<Order>().Session);
    }

    [Fact]
    public void Disposing_the_session_closes_the_read_connection()
    {
        var opened = new List<SqliteConnection>();
        var session = Session(new Route { Reads = true }, opened);
        _ = session.Query<Order>();

        session.Dispose();

        Assert.Equal(System.Data.ConnectionState.Closed, opened.Single().State);
    }
}
