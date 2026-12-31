using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     pyHanko (Matthias Valvekens), the open validator of PDF signatures that implements the ETSI long-term validation of
///     PAdES, at pinned versions in an image built from <c>PyHanko/Dockerfile</c>. One container is kept running for the suite,
///     with no network: every certificate, list and response must come from the file, so a file that passes holds its own
///     validation data. Without Docker the suite fails: it exists to run pyHanko.
/// </summary>
public sealed class PyHankoFixture : IAsyncLifetime
{
    /// <summary>The image's name, with the pyHanko version the Dockerfile pins.</summary>
    public const string Image = "pragmatic/pyhanko:0.38.3";

    private IFutureDockerImage? _image;
    private IContainer? _container;
    private int _files;

    public async Task InitializeAsync()
    {
        _image = new ImageFromDockerfileBuilder()
            .WithDockerfileDirectory(Path.Combine(AppContext.BaseDirectory, "PyHanko"))
            .WithDockerfile("Dockerfile")
            .WithName(Image)
            .Build();
        await _image.CreateAsync();
        _container = new ContainerBuilder(_image)
            .WithCreateParameterModifier(parameters => (parameters.HostConfig ??= new()).NetworkMode = "none")
            .Build();
        await _container.StartAsync();
    }

    /// <summary>pyHanko's verdict on each signature of <paramref name="pdf" />, trusting only <paramref name="root" />, in the mode validate.py names.</summary>
    public async Task<IReadOnlyList<JsonElement>> ValidateAsync(byte[] pdf, X509Certificate2 root, string mode)
    {
        var container = _container ?? throw new InvalidOperationException("The pyHanko container did not start.");
        var name = "/data/file-" + Interlocked.Increment(ref _files).ToString(CultureInfo.InvariantCulture);
        await container.CopyAsync(pdf, name + ".pdf");
        await container.CopyAsync(Encoding.ASCII.GetBytes(root.ExportCertificatePem()), name + ".pem");
        var result = await container.ExecAsync(["python", "/opt/pragmatic/validate.py", name + ".pdf", name + ".pem", mode]);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"pyHanko failed (exit {result.ExitCode}): {result.Stderr}{result.Stdout}");
        return [.. result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Parse)];
    }

    private static JsonElement Parse(string line)
    {
        using var document = JsonDocument.Parse(line);
        return document.RootElement.Clone();
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
        if (_image is not null)
            await _image.DisposeAsync();
    }
}
