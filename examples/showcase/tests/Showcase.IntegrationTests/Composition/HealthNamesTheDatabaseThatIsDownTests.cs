using System.Net;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Composition;

/// <summary>
///     <c>/health</c> answers for the databases the host composes. Its only check was the host's lifecycle and the messaging
///     contributors, so with the database down it answered Healthy, and an orchestrator kept routing traffic to a host that could
///     neither read nor write. The host generates one contributor per database it composes, with no line of the application's.
/// </summary>
/// <remarks>
///     A database of its own, not the collection's: the test stops it under a running host, as an outage would.
/// </remarks>
public sealed class HealthNamesTheDatabaseThatIsDownTests : IAsyncLifetime
{
    private readonly PostgresFixture _database = new();
    private ShowcaseWebFactory _host = null!;

    public async Task InitializeAsync()
    {
        await _database.InitializeAsync();
        _host = new ShowcaseWebFactory(_database);
    }

    public async Task DisposeAsync()
    {
        await _host.DisposeAsync();
        await _database.DisposeAsync();
    }

    [Fact]
    public async Task WithTheDatabaseStopped_HealthIsUnhealthy_AndNamesEachDatabase_WithoutItsConnectionString()
    {
        using var client = _host.CreateClient();

        // The control: up, the same endpoint answers Healthy and already names both databases.
        using (var up = await client.GetAsync("/health"))
        {
            var body = await up.Content.ReadAsStringAsync();
            up.StatusCode.Should().Be(HttpStatusCode.OK, body);
            body.Should().Contain("\"Database.ShowcaseAppDatabase\":{\"status\":\"Healthy\"");
            body.Should().Contain("\"Database.ShowcaseFinancialDatabase\":{\"status\":\"Healthy\"");
        }

        await _database.StopDatabaseAsync();

        using var down = await client.GetAsync("/health");
        var report = await down.Content.ReadAsStringAsync();

        down.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable, report);
        report.Should().Contain("\"status\":\"Unhealthy\"");
        report.Should().Contain("\"Database.ShowcaseAppDatabase\":{\"status\":\"Unhealthy\"");
        report.Should().Contain("\"Database.ShowcaseFinancialDatabase\":{\"status\":\"Unhealthy\"");

        // What an operator must not read off a public probe: the connection string or a piece of one. The report names the exception's
        // type and never its message, which DatabaseHealthContributorTests proves on a message that carries one.
        report.Should().NotContain(_database.AppConnectionString);
        report.Should().NotContain(_database.FinancialConnectionString);
        report.Should().NotContain("Password", "no credential of any engine's connection string");
        report.Should().NotContain("://", "no address of a server");
    }
}
