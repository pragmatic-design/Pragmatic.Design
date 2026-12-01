using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

namespace Pragmatic.Persistence.Documents.Core.Tests;

/// <summary>
///     A container builder whose containers have exited by the time Testcontainers reads their port bindings: one order of a race that otherwise
///     depends on how fast the process exits (#1075). Every fluent call goes through <see cref="Merge" />, so the configuration stays on this type
///     and <see cref="Build" /> makes an <see cref="ExitedBeforeItsPortsAreReadContainer" />.
/// </summary>
public sealed class ExitedBeforeItsPortsAreReadBuilder : ContainerBuilder
{
    public ExitedBeforeItsPortsAreReadBuilder(string image)
        : base(image)
    {
    }

    private ExitedBeforeItsPortsAreReadBuilder(IContainerConfiguration configuration)
        : base(configuration)
    {
    }

    public override IContainer Build()
    {
        Validate();
        return new ExitedBeforeItsPortsAreReadContainer(DockerResourceConfiguration);
    }

    protected override ContainerBuilder Merge(IContainerConfiguration oldValue, IContainerConfiguration newValue)
        => new ExitedBeforeItsPortsAreReadBuilder(new ContainerConfiguration(oldValue, newValue));
}
