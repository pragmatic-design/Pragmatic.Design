using System.Globalization;
using System.Xml.Linq;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     The veraPDF validator (veraPDF Consortium), the reference the PDF/A and PDF/UA parts are checked against, from its
///     official image at a pinned version. One container is kept running for the suite and each file is validated in it by
///     an exec: a container per file would start a JVM each time. Without Docker the suite fails: it exists to run veraPDF.
/// </summary>
public sealed class VeraPdfFixture : IAsyncLifetime
{
    /// <summary>The image, pinned: a newer veraPDF can add rules, and a file that passed would then fail with no change of ours.</summary>
    public const string Image = "verapdf/cli:v1.30.4";

    private IContainer? _container;
    private int _files;

    public async Task InitializeAsync()
    {
        _container = new ContainerBuilder(Image)
            .WithEntrypoint("sleep", "infinity")
            .Build();
        await _container.StartAsync();
    }

    /// <summary>Validates <paramref name="pdf" /> against <paramref name="flavour" /> (veraPDF's name: ua1, 2a, 2u, 3a, 3u…).</summary>
    public async Task<VeraPdfReport> ValidateAsync(byte[] pdf, string flavour)
    {
        var container = _container ?? throw new InvalidOperationException("The veraPDF container did not start.");
        var path = "/data/file-" + Interlocked.Increment(ref _files).ToString(CultureInfo.InvariantCulture) + ".pdf";
        await container.CopyAsync(pdf, path);
        var result = await container.ExecAsync(["/opt/verapdf/verapdf", "--flavour", flavour, "--format", "xml", path]);
        if (result.Stdout.IndexOf("<report", StringComparison.Ordinal) < 0)
            throw new InvalidOperationException($"veraPDF wrote no report (exit {result.ExitCode}): {result.Stderr}{result.Stdout}");
        return VeraPdfReport.Parse(XDocument.Parse(result.Stdout));
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }
}
