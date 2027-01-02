using System.Globalization;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     Mustang, the open Factur-X / ZUGFeRD validator, in a container built from <c>Mustang/Dockerfile</c> with no network. One
///     container is kept running for the suite and each file is validated in it by an exec. Without Docker the suite fails: it
///     exists to run Mustang.
/// </summary>
public sealed class MustangFixture : IAsyncLifetime
{
    public const string Image = "pragmatic/mustang:2.27.0";

    private IFutureDockerImage? _image;
    private IContainer? _container;
    private int _files;

    public async Task InitializeAsync()
    {
        _image = new ImageFromDockerfileBuilder()
            .WithDockerfileDirectory(Path.Combine(AppContext.BaseDirectory, "Mustang"))
            .WithDockerfile("Dockerfile")
            .WithName(Image)
            .Build();
        await _image.CreateAsync();
        _container = new ContainerBuilder(_image)
            .WithCreateParameterModifier(parameters => (parameters.HostConfig ??= new()).NetworkMode = "none")
            .Build();
        await _container.StartAsync();
    }

    /// <summary>Mustang's validation of <paramref name="pdf" />: its exit code and the XML report it writes.</summary>
    public async Task<(long? ExitCode, string Report)> ValidateAsync(byte[] pdf)
    {
        var container = _container ?? throw new InvalidOperationException("The Mustang container did not start.");
        var path = "/data/invoice-" + Interlocked.Increment(ref _files).ToString(CultureInfo.InvariantCulture) + ".pdf";
        await container.CopyAsync(pdf, path);
        var result = await container.ExecAsync(["java", "-jar", "/opt/mustang.jar", "--action", "validate", "--source", path, "--no-notices"]);
        return (result.ExitCode, result.Stdout + result.Stderr);
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
        if (_image is not null)
            await _image.DisposeAsync();
    }
}
