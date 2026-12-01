using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

namespace Pragmatic.Persistence.Documents.Core.Tests;

/// <summary>
///     Starts the container, then holds until Docker reports it exited (Docker's wait endpoint, behind <c>GetExitCodeAsync</c>). Testcontainers
///     reads the port bindings right after this returns, and an exited container has none: the window the CI run fell into, open on every run.
/// </summary>
public sealed class ExitedBeforeItsPortsAreReadContainer(IContainerConfiguration configuration) : DockerContainer(configuration)
{
    protected override async Task UnsafeStartContainerAsync(CancellationToken ct = default)
    {
        await base.UnsafeStartContainerAsync(ct);
        await GetExitCodeAsync(ct);
    }
}
