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

    /// <summary>
    ///     Copies <paramref name="files" /> into the container, runs <c>encryption.py</c> in <paramref name="mode" /> with
    ///     <paramref name="arguments" />, where <c>{name}</c> stands for the container path of the file of that name, and returns
    ///     the JSON it prints.
    /// </summary>
    public Task<JsonElement> EncryptionAsync(string mode, IReadOnlyList<string> arguments, params (string Name, byte[] Content)[] files)
        => ScriptAsync("encryption.py", mode, arguments, files);

    /// <summary>As <see cref="EncryptionAsync" />, with <c>extraction.py</c>: what PyMuPDF reads of a page's text.</summary>
    public Task<JsonElement> ExtractionAsync(string mode, IReadOnlyList<string> arguments, params (string Name, byte[] Content)[] files)
        => ScriptAsync("extraction.py", mode, arguments, files);

    private async Task<JsonElement> ScriptAsync(string script, string mode, IReadOnlyList<string> arguments, (string Name, byte[] Content)[] files)
    {
        var container = _container ?? throw new InvalidOperationException("The pyHanko container did not start.");
        var folder = "/data/run-" + Interlocked.Increment(ref _files).ToString(CultureInfo.InvariantCulture) + "/";
        foreach (var (name, content) in files)
            await container.CopyAsync(content, folder + name);
        var resolved = arguments.Select(a => a.StartsWith('{') && a.EndsWith('}') ? folder + a[1..^1] : a);
        var result = await container.ExecAsync(["python", "/opt/pragmatic/" + script, mode, .. resolved]);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"{script} {mode} failed (exit {result.ExitCode}): {result.Stderr}{result.Stdout}");
        return Parse(result.Stdout.Trim());
    }

    /// <summary>A file the container wrote, by its path there.</summary>
    public Task<byte[]> ReadAsync(string path)
        => (_container ?? throw new InvalidOperationException("The pyHanko container did not start.")).ReadFileAsync(path);

    /// <summary>What a script under <c>/opt/pragmatic</c> prints, run with no arguments.</summary>
    public async Task<string> PrintAsync(string script)
    {
        var container = _container ?? throw new InvalidOperationException("The pyHanko container did not start.");
        var result = await container.ExecAsync(["python", "-I", "/opt/pragmatic/" + script]);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"{script} failed (exit {result.ExitCode}): {result.Stderr}");
        return result.Stdout;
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
