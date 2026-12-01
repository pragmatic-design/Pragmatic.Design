using System.Diagnostics;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Xunit;

namespace Pragmatic.Persistence.Documents.Core.Tests;

/// <summary>
///     A MongoDB container that exits during its start fails the start well inside the two-minute wait, with its log. The wait only counted the
///     readiness line, so a <c>mongod</c> that had exited was waited on for the full two minutes and reported as a timeout, its own reason never
///     shown: on the runners' Linux 7 kernel, MongoDB 8 refuses to start, and every suite that starts it read as slow (#406, #456).
/// </summary>
/// <remarks>
///     Whether the exit is seen by <see cref="LoggedUnlessExited" /> or by Testcontainers' port check depends on how fast <c>mongod</c> exits, so
///     both orders are tested, the second held open by <see cref="ExitedBeforeItsPortsAreReadBuilder" /> (#1075). The clock starts when the
///     container is created, after the image pull: <c>Starting</c> is raised only once the port check has passed, so in the second order never.
/// </remarks>
public class AMongoThatExitsFailsAtOnceTests
{
    [Fact]
    public async Task AMongodThatRefusesItsOptions_FailsTheStartWithinSeconds_WithItsLog()
    {
        // mongod rejects an unknown option and exits: what a refusal to start looks like from the outside.
        await AssertTheStartFailsWithTheLog(MongoServer.Start(new ContainerBuilder("mongo:9").WithCommand("--not-an-option")));
    }

    [Fact]
    public async Task AMongodThatExitsBeforeItsPortsAreRead_FailsTheStartWithinSeconds_WithItsLog()
    {
        await AssertTheStartFailsWithTheLog(MongoServer.Start(new ExitedBeforeItsPortsAreReadBuilder("mongo:9").WithCommand("--not-an-option")));
    }

    private static async Task AssertTheStartFailsWithTheLog(IContainer container)
    {
        await using var dispose = container.ConfigureAwait(false);

        // From the creation of the container, not of StartAsync: that also pulls the image, and a runner that has not pulled it yet spent most of
        // the bound on the network (30.02s on a merge queue run), which is not the wait this test is about.
        var clock = new Stopwatch();
        container.Created += (_, _) => clock.Start();
        var failure = await MongoServer.TryStartAsync(container);
        clock.Stop();

        Assert.NotNull(failure);
        Assert.True(clock.ElapsedTicks > 0, $"the container was created: the failure is the start's, not the pull's or the create's; {failure}");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"the start failed after {clock.Elapsed}: {failure}");
        Assert.Contains("not-an-option", failure, StringComparison.Ordinal);
    }
}
