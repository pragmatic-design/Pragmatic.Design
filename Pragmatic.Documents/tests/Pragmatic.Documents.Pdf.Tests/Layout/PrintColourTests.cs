using System.Text;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     CMYK and spot colours in the model, as the renderer writes them: process CMYK as DeviceCMYK, a spot colour as a
///     Separation whose alternate is its CMYK, each drawn back by Pragmatic.Pdf's own rasterizer in the colour it stands for.
/// </summary>
public class PrintColourTests
{
    private const string Pantone = "spot(\"PANTONE 185 C\", 1, cmyk(0, 0.91, 0.76, 0))";

    /// <summary>A paragraph whose background, a block as wide as the text column, is in the colour given.</summary>
    internal static DocumentModel Swatch(string colour, string title = "Swatch") => new()
    {
        Title = title,
        Pages =
        [
            new DocumentPage
            {
                Content =
                [
                    new ParagraphNode
                    {
                        Style = new NodeStyle { BackgroundColor = colour, FontSize = 40 },
                        Children = [new TextNode { Content = "Swatch" }],
                    },
                ],
            },
        ],
    };

    private static PdfRenderOptions Options(PdfConformance conformance = PdfConformance.None)
        => new() { PreferPackagedFonts = true, Conformance = conformance };

    [Fact]
    public void A_spot_colour_is_a_separation_whose_alternate_is_its_cmyk()
    {
        var pdf = PdfRenderer.Render(Swatch(Pantone), options: Options());

        var reader = PdfDocumentReader.Open(pdf);
        var resources = reader.Resolve(reader.Pages[0].Attribute("Resources")) as PdfDictionary;
        var spaces = reader.Get<PdfDictionary>(resources, "ColorSpace")!;
        Assert.Equal(1, spaces.Count);
        var (key, value) = spaces.Entries[0];
        var name = key.Value;
        var separation = Assert.IsType<PdfArray>(reader.Resolve(value));
        Assert.Equal("Separation", Assert.IsType<PdfName>(separation[0]).Value);
        Assert.Equal("PANTONE 185 C", Assert.IsType<PdfName>(separation[1]).Value);
        Assert.Equal("DeviceCMYK", Assert.IsType<PdfName>(separation[2]).Value);
        var function = Assert.IsType<PdfDictionary>(reader.Resolve(separation[3]));
        Assert.Equal([0, 0.91, 0.76, 0], Numbers(reader.Get<PdfArray>(function, "C1")!));
        Assert.Equal([0, 0, 0, 0], Numbers(reader.Get<PdfArray>(function, "C0")!));
        Assert.Contains($"/{name} cs\n1 scn", Content(reader), StringComparison.Ordinal);

        // The rasterizer reads the Separation through its alternate: a red with no cyan or black.
        Assert.True(Count(pdf, static (r, g, b) => r > 200 && g < 90 && b < 120) > 1000, "no red swatch drawn");
    }

    [Fact]
    public void A_cmyk_colour_is_written_as_device_cmyk()
    {
        var pdf = PdfRenderer.Render(Swatch("cmyk(1, 0, 0, 0)"), options: Options());

        var reader = PdfDocumentReader.Open(pdf);
        Assert.Contains("1 0 0 0 k", Content(reader), StringComparison.Ordinal);
        Assert.True(Count(pdf, static (r, g, b) => r < 60 && g > 150 && b > 150) > 1000, "no cyan swatch drawn");
    }

    [Fact]
    public void A_spot_tint_paints_less_ink()
    {
        var pdf = PdfRenderer.Render(Swatch("spot(\"PANTONE 185 C\", 40%, cmyk(0, 0.91, 0.76, 0))"), options: Options());

        Assert.Contains(" cs\n0.4 scn", Content(PdfDocumentReader.Open(pdf)), StringComparison.Ordinal);
        // 40% of the ink: a pink, lighter than the full tint's red.
        Assert.True(Count(pdf, static (r, g, b) => r > 230 && g is > 120 and < 200) > 1000, "no pink swatch drawn");
    }

    [Fact]
    public void One_ink_with_two_alternates_is_refused()
    {
        var model = Swatch(Pantone) with
        {
            Pages =
            [
                new DocumentPage { Content = [.. Swatch(Pantone).Pages[0].Content, .. Swatch("spot(\"PANTONE 185 C\", 1, cmyk(0, 1, 1, 0))").Pages[0].Content] },
            ],
        };

        var error = Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(model, options: Options()));
        Assert.Contains("PANTONE 185 C", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("cmyk(0, 0.91, 0.76, 0)")]
    [InlineData(Pantone)]
    public void Pdfa_refuses_a_print_colour_its_srgb_intent_cannot_hold(string colour)
    {
        var error = Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(Swatch(colour), options: Options(PdfConformance.PdfA2b)));

        Assert.Contains("CMYK or spot", error.Message, StringComparison.Ordinal);
        Assert.NotEmpty(PdfRenderer.Render(Swatch("#FF1749"), options: Options(PdfConformance.PdfA2b)));
    }

    [Fact]
    public void What_is_not_a_colour_fails_the_render_with_the_forms_it_takes()
    {
        var error = Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(Swatch("cmyk(0, 2, 0, 0)"), options: Options()));

        Assert.Contains("spot(name, tint, cmyk(c, m, y, k))", error.Message, StringComparison.Ordinal);
    }

    internal static string Content(PdfDocumentReader reader)
    {
        var contents = reader.Get<PdfArray>(reader.Pages[0].Dictionary, "Contents")!;
        var text = new StringBuilder();
        for (var i = 0; i < contents.Count; i++)
            text.Append(Encoding.Latin1.GetString(Assert.IsType<PdfStream>(reader.Resolve(contents[i])).Decode().Span)).Append('\n');
        return text.ToString();
    }

    /// <summary>How many pixels of the first page, drawn by Pragmatic.Pdf, satisfy <paramref name="match" />.</summary>
    internal static int Count(byte[] pdf, Func<byte, byte, byte, bool> match)
    {
        using var pixels = PdfDocument.Open(pdf).Value.RenderPage(1).Value;
        var rgba = pixels.Pixels;
        var count = 0;
        for (var i = 0; i + 3 < rgba.Length; i += 4)
        {
            if (match(rgba[i], rgba[i + 1], rgba[i + 2]))
                count++;
        }

        return count;
    }

    private static double[] Numbers(PdfArray array)
        => [.. Enumerable.Range(0, array.Count).Select(i => Math.Round(Assert.IsType<PdfNumber>(array[i]).Value, 4))];
}
