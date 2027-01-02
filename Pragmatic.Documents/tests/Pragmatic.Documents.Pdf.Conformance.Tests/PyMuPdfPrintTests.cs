using System.Text.Json;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf;
using Xunit;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     A PDF/X-4 file with a spot colour, read by PyMuPDF (MuPDF) in the pinned image: the boxes a press trims and bleeds to,
///     the Separation with its CMYK alternate, the output intent, and the colours MuPDF draws, with no warning while it reads.
/// </summary>
[Collection(PyHankoCollection.Name)]
public class PyMuPdfPrintTests(PyHankoFixture pyHanko)
{
    private static DocumentModel Print() => new()
    {
        Title = "Print",
        Bleed = 3,
        Pages =
        [
            new DocumentPage
            {
                Content =
                [
                    new ParagraphNode { Style = new NodeStyle { Color = "#1060C0" }, Children = [new TextNode { Content = "RGB text, in the ICC-based sRGB" }] },
                    new ParagraphNode
                    {
                        Style = new NodeStyle { BackgroundColor = "spot(\"PANTONE 185 C\", 1, cmyk(0, 0.91, 0.76, 0))", FontSize = 60 },
                        Children = [new TextNode { Content = "Spot" }],
                    },
                ],
            },
        ],
    };

    private static PdfRenderOptions Options() => new()
    {
        PreferPackagedFonts = true,
        Conformance = PdfConformance.PdfX4,
        OutputIntent = new PdfOutputIntent
        {
            Profile = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "cmyk-press.icc")), Identifier = "Test CMYK",
        },
    };

    [Fact]
    public async Task MuPdf_reads_the_boxes_the_separation_and_the_intent_and_draws_the_spot_colour()
    {
        var pdf = PdfRenderer.Render(Print(), options: Options());

        var read = await pyHanko.ExtractionAsync("print", ["{file.pdf}"], ("file.pdf", pdf));

        Assert.Empty(read.GetProperty("warnings").GetString()!);
        var boxes = read.GetProperty("boxes");
        var bleed = 3 * 72 / 25.4;
        AssertBox([0, 0, 595.276, 841.89], boxes.GetProperty("TrimBox").GetString()!);
        AssertBox([-bleed, -bleed, 595.276 + bleed, 841.89 + bleed], boxes.GetProperty("BleedBox").GetString()!);
        AssertBox([-bleed, -bleed, 595.276 + bleed, 841.89 + bleed], boxes.GetProperty("MediaBox").GetString()!);

        var spaces = read.GetProperty("spaces").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
        Assert.StartsWith("[/ICCBased", spaces["sRGB"], StringComparison.Ordinal);
        var separation = Assert.Single(spaces, s => s.Key != "sRGB").Value;
        Assert.StartsWith("[/Separation/PANTONE#20185#20C/DeviceCMYK", separation.Replace(" ", "", StringComparison.Ordinal), StringComparison.Ordinal);
        var intent = Assert.Single(read.GetProperty("intents").EnumerateArray()).GetString()!;
        Assert.Contains("/S /GTS_PDFX", intent, StringComparison.Ordinal);
        Assert.Contains("/DestOutputProfile", intent, StringComparison.Ordinal);

        // MuPDF draws the ink through its alternate, CMYK read against the output intent: a red, with little green or blue.
        var red = Colours(read).Where(c => c.Rgb[0] >= 200 && c.Rgb[1] <= 96 && c.Rgb[2] <= 120).Sum(c => c.Pixels);
        Assert.True(red > 1000, $"MuPDF drew {red} red pixels: {read.GetProperty("colours")}");
    }

    private static void AssertBox(double[] expected, string array)
    {
        var values = array.Trim('[', ']').Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(4, values.Length);
        for (var i = 0; i < 4; i++)
            Assert.True(Math.Abs(expected[i] - values[i]) < 0.01, $"{array} is not [{string.Join(' ', expected)}]");
    }

    private static IEnumerable<(int[] Rgb, int Pixels)> Colours(JsonElement read)
        => read.GetProperty("colours").EnumerateArray().Select(c => (c.GetProperty("rgb").EnumerateArray().Select(v => v.GetInt32()).ToArray(), c.GetProperty("pixels").GetInt32()));
}
