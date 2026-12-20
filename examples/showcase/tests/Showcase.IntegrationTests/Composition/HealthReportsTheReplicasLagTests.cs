using System.Net;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Composition;

/// <summary>
///     <c>/health</c> answers for a database's read connection too (#1146): the EF Core host generates the contributor for a database that
///     declares a read key, and an engine host registers it over its own session. It reports the replica's lag, asked of the read connection
///     itself.
/// </summary>
/// <remarks>
///     The suite's replica is a second database, not a standby: PostgreSQL reports it not in recovery (0 s behind), and MongoDB does not say a
///     lag at all (not measurable). What is proved is that the check reaches the read connection on a real server; a lag over the limit is
///     the contributor's own test (ReplicaLagHealthContributorTests).
/// </remarks>
public class HealthReportsTheReplicasLagTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    protected override bool NeedsItsOwnHost => true;

    protected override IReadOnlyDictionary<string, string?>? OwnHostSettings => new Dictionary<string, string?>
    {
        ["ConnectionStrings:App:Read"] = Fixture.ReplicaConnectionString,
    };

    [Fact]
    public async Task ADatabaseWithAReadConnection_HasItInTheHealthReport()
    {
        using var response = await Client.GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        body.Should().Contain("\"Database.ShowcaseAppDatabase.Read\":{\"status\":\"Healthy\"");
        // Not "has no read connection set": the check asked the read connection. (The JSON writes the apostrophes as '.)
        body.Should().Contain("\"message\":\"The read connection of ");
        body.Should().NotContain("Database.ShowcaseFinancialDatabase.Read", "the Financial database declares no read key");
        body.Should().NotContain(Fixture.ReplicaConnectionString);
    }

    [Fact]
    public async Task WithoutAReadConnection_TheReportSaysTheReadsUseThePrimary()
    {
        using var client = Fixture.SharedHost.CreateClient();
        using var response = await client.GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        body.Should().Contain("has no read connection set: its reads use the primary");
    }
}
