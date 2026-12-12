using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Composition.ControlPlane;
using Pragmatic.ControlPlane;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Composition.Tests.ControlPlane;

/// <summary>
///     What the generated database health check reports. EF Core's <c>CanConnectAsync</c> answers false and keeps its exception; the
///     engines' sessions throw what the provider threw, and a provider's message can carry the server's address, the user or a
///     connection string, which a health endpoint must not publish.
/// </summary>
public sealed class DatabaseHealthContributorTests
{
    private static readonly IServiceScopeFactory Scopes = new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

    private static DatabaseHealthContributor Contributor(Func<IServiceProvider, CancellationToken, Task<bool>> probe)
        => new("OrdersDatabase", Scopes, probe) { Timeout = TimeSpan.FromMilliseconds(200) };

    [Fact]
    public async Task AProbeThatThrows_IsUnhealthy_NamingTheDatabase_AndNotTheExceptionsMessage()
    {
        var report = await Contributor((_, _) => throw new InvalidOperationException("Host=db.internal;Username=orders;Password=s3cret"))
            .CheckAsync();

        report.Status.Should().Be(ContributorHealthStatus.Unhealthy);
        report.Message.Should().Contain("OrdersDatabase");
        report.Message.Should().Contain(nameof(InvalidOperationException));
        report.Message.Should().NotContain("s3cret");
        report.Message.Should().NotContain("db.internal");
    }

    [Fact]
    public async Task AProbeThatAnswersFalse_IsUnhealthy()
        => (await Contributor((_, _) => Task.FromResult(false)).CheckAsync()).Status.Should().Be(ContributorHealthStatus.Unhealthy);

    [Fact]
    public async Task AProbeThatDoesNotAnswer_IsUnhealthy_AfterTheTimeout()
    {
        var report = await Contributor(static async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
            return true;
        }).CheckAsync();

        report.Status.Should().Be(ContributorHealthStatus.Unhealthy);
        report.Message.Should().Contain("did not answer");
    }

    /// <summary>The control: a database that answers is healthy, under the name the aggregated report keys it by.</summary>
    [Fact]
    public async Task AProbeThatAnswers_IsHealthy()
    {
        var contributor = Contributor((_, _) => Task.FromResult(true));

        (await contributor.CheckAsync()).Status.Should().Be(ContributorHealthStatus.Healthy);
        contributor.Name.Should().Be("Database.OrdersDatabase");
    }
}
