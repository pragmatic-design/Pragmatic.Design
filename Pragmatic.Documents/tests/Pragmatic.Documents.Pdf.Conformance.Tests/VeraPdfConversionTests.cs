using Pragmatic.Pdf;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     An existing file that is not PDF/A converted to PDF/A-2b and validated by veraPDF; and one whose font no substitute
///     has, whose report names it and writes nothing.
/// </summary>
public class VeraPdfConversionTests(VeraPdfFixture veraPdf) : IClassFixture<VeraPdfFixture>
{
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_sample_fails_pdfa_2b_as_it_is()
    {
        var report = await veraPdf.ValidateAsync(NonConformingSample.Build(), "2b");

        Assert.False(report.IsCompliant, report.ToString());
    }

    [Fact]
    public async Task A_non_conforming_file_converts_to_pdfa_2b()
    {
        var document = PdfDocument.Open(NonConformingSample.Build()).Value;

        var conversion = document.ConvertToPdfA2b(new PdfArchiveOptions { Now = Now }).Value;

        Assert.True(conversion.Converted, string.Join("\n", conversion.Blocked));
        Assert.Contains(conversion.Changed, c => c.StartsWith("Embedded LiberationSans for the font 'Helvetica'", StringComparison.Ordinal));
        Assert.Contains(conversion.Changed, c => c.StartsWith("Embedded LiberationSerif for the font 'Times-Roman'", StringComparison.Ordinal));
        Assert.Contains(conversion.Changed, c => c.Contains("JavaScript action", StringComparison.Ordinal));
        var report = await veraPdf.ValidateAsync(conversion.File!, "2b");
        Assert.True(report.IsCompliant, report.ToString());

        // The text reads as it did: the codes keep their glyphs, the apostrophe included.
        var text = PdfDocument.Open(conversion.File!).Value.ExtractText(1).Value;
        Assert.Contains("Archive me, café", text, StringComparison.Ordinal);
        Assert.Contains("it’s Times", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_font_with_no_substitute_blocks_the_conversion_and_is_named()
    {
        var pdf = NonConformingSample.Build("<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>");

        var conversion = PdfDocument.Open(pdf).Value.ConvertToPdfA2b(new PdfArchiveOptions { Now = Now }).Value;

        Assert.False(conversion.Converted);
        Assert.Null(conversion.File);
        var blocked = Assert.Single(conversion.Blocked);
        Assert.StartsWith("The font 'Symbol' (object 12, first on page 1) is a symbolic font", blocked, StringComparison.Ordinal);
    }
}
