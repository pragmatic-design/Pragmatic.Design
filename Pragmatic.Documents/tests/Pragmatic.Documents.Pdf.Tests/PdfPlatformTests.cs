using Pragmatic.Testing.Assertions;
using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Tests;

/// <summary>
///     Rendering is managed: it runs wherever .NET does, with no native library and no system font service. The
///     native engine shipped for win-x64 and linux-x64 only, and on Linux found its fonts through fontconfig.
/// </summary>
public class PdfPlatformTests
{
    [Fact]
    public void Render_NullModel_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => PdfRenderer.Render(null!));
    }

    [Fact]
    public void IsSupported_IsTrueOnEveryPlatform()
    {
        PdfRenderer.IsSupported.Should().BeTrue();
    }

    /// <summary>With the packaged fonts preferred, a render reads no font from the machine: the same document gives the same bytes anywhere.</summary>
    [Fact]
    public void Render_WithPackagedFontsAndAFixedClock_GivesTheSameBytesTwice()
    {
        var model = new DocumentBuilder().Title("Same").Page(p => p.Text("The same bytes, twice.")).Build();
        var options = new PdfRenderOptions { PreferPackagedFonts = true, Now = new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.Zero) };

        var first = PdfRenderer.Render(model, options: options);
        var second = PdfRenderer.Render(model, options: options);

        second.Should().Equal(first);
        System.Text.Encoding.Latin1.GetString(first).Should().Contain("NotoSans-Regular");
    }
}
