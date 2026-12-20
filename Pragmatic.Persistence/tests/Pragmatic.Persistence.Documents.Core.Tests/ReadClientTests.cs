using Pragmatic.Persistence.Documents.Mongo;
using Pragmatic.Persistence.Documents.Workload;
using Xunit;

namespace Pragmatic.Persistence.Documents.Core.Tests;

/// <summary>
///     A session's read client (#1146): which session a query starts on, as the route and the transaction decide. Nothing is sent — a client
///     connects at its first command, and the query's <see cref="DocQuery{T}.Session" /> says where it would run.
/// </summary>
public sealed class ReadClientTests
{
    private const string Primary = "mongodb://primary.invalid/app";
    private const string Secondary = "mongodb://secondary.invalid/app_replica";

    private sealed class Route
    {
        public bool Reads { get; set; }
    }

    private static DocSession Session(Route route, MongoClient read)
        => new(new MongoClient(Primary), "app")
        {
            ReadClient = read,
            ReadDatabase = "app_replica",
            ReadsOnReadConnection = () => route.Reads,
        };

    [Fact]
    public void A_read_starts_on_the_read_client_and_a_write_route_on_the_primary()
    {
        var route = new Route { Reads = true };
        var read = new MongoClient(Secondary);
        var session = Session(route, read);

        var reading = session.Query<OrderDocument>().Session;
        Assert.NotSame(session, reading);
        Assert.Same(read, reading.Mongo);
        Assert.Equal("app_replica", reading.Database);
        Assert.Same(reading, session.Query<OrderDocument>().Session); // one read side per session

        route.Reads = false;
        Assert.Same(session, session.Query<OrderDocument>().Session);
    }

    [Fact]
    public void Inside_a_transaction_a_read_stays_on_the_primary()
    {
        var session = Session(new Route { Reads = true }, new MongoClient(Secondary));

        // Not disposed: ending the transaction sends endSessions, and there is no server. Nothing was started on it.
        _ = session.BeginTransaction();

        Assert.Same(session, session.Query<OrderDocument>().Session);
    }

    [Fact]
    public void Without_a_read_client_every_read_is_on_the_primary()
    {
        var session = new DocSession(new MongoClient(Primary), "app") { ReadsOnReadConnection = () => true };

        Assert.Same(session, session.Query<OrderDocument>().Session);
    }
}
