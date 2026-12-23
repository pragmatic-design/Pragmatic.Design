using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Pragmatic.Composition.ControlPlane;
using Pragmatic.Composition.Hosting;
using Pragmatic.ControlPlane;
using Pragmatic.Maintenance;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Composition.Tests.Hosting;

/// <summary>
///     When the host's start returns, the host is Ready. The state used to move to Ready from the first line of a
///     background loop, which .NET runs on the thread pool after the start has returned: for that moment the server
///     already answered and <c>/health</c> said Unhealthy, "Host state: Starting", to whoever asked first.
/// </summary>
/// <remarks>
///     The loop's transitions are held until the assertion has read the state (<see cref="ReadyHeldOffTheStartingThread"/>),
///     so the window is open on every run, not on the runs where the thread pool happens to be slow.
/// </remarks>
public sealed class TheHostIsReadyWhenItsStartReturnsTests
{
    [Fact]
    public async Task WhenStartReturns_TheStateIsReady_WithoutWaitingForTheBackgroundLoop()
    {
        var status = new ReadyHeldOffTheStartingThread();
        using var host = new HostBuilder()
            .ConfigureServices(services =>
            {
                services.AddSingleton<IHostStatus>(status);
                services.AddSingleton<IMaintenanceMode>(new MaintenanceModeService());
                services.AddHostedService<HostStatusSyncService>();
            })
            .Build();

        Exception? failure = null;
        var starter = new Thread(() =>
        {
            status.StartingThread = Environment.CurrentManagedThreadId;
            try
            {
                host.StartAsync().GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        starter.Start();
        starter.Join();

        var atStart = status.State;
        status.Release();
        await host.StopAsync();

        failure.Should().BeNull();
        atStart.Should().Be(HostState.Ready, "the start has returned, so the host is ready to be asked");
    }
}
