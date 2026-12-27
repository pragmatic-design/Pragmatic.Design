using Pragmatic.Testing.Assertions;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf.Tests;

public class PdfRenderOptionsTests
{
    private static DocumentModel MultiPage(int pageCount)
    {
        var pages = new List<DocumentPage>(pageCount);
        for (var i = 0; i < pageCount; i++)
            pages.Add(new DocumentPage
            {
                Content = [new TextNode { Content = $"Page {i + 1}" }]
            });
        return new DocumentModel { Title = "Pages", Pages = pages };
    }

    /// <summary>
    ///     A document of many pages keeps its document information. The removed <c>BatchPageCount</c> rendered
    ///     each batch of pages on its own and merged them, and the merged file named no /Info at all (#294).
    /// </summary>
    [Fact]
    public void Render_ManyPages_KeepsTheDocumentInformation()
    {
        var pdf = PdfRenderer.Render(MultiPage(25));

        var reader = PdfDocumentReader.Open(pdf);
        reader.PageCount.Should().Be(25);
        reader.Info.Should().NotBeNull("the trailer names the document information");
        var title = reader.Get<PdfString>(reader.Info, "Title");
        title.Should().NotBeNull();
        title!.Bytes.ToArray().Should().Equal(PdfString.FromText("Pages").Bytes.ToArray());
    }

    [Fact]
    public void Render_NullOptions_RendersNormally()
    {
        var model = MultiPage(3);

        var pdf = PdfRenderer.Render(model);

        pdf.Should().StartWith("%PDF"u8.ToArray());
    }

    /// <summary>
    ///     A custom font the document names is the one embedded: the native engine refused CustomFonts outright. The
    ///     face is a CFF font of a family no machine has, so its program (FontFile3) is in the file only when it is
    ///     given; the fallback faces are TrueType.
    /// </summary>
    [Fact]
    public void Render_WithCustomFonts_EmbedsTheFontTheDocumentNames()
    {
        var model = new DocumentBuilder().Page(p => p.Text("Set in the custom face.", new NodeStyle { FontFamily = "Pragmatic CFF Test Sans" })).Build();
        var font = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Fonts", "PragmaticCffTestSans.otf"));

        var without = System.Text.Encoding.Latin1.GetString(PdfRenderer.Render(model, options: new PdfRenderOptions { PreferPackagedFonts = true }));
        var with = System.Text.Encoding.Latin1.GetString(PdfRenderer.Render(model, options: new PdfRenderOptions { PreferPackagedFonts = true, CustomFonts = [font] }));

        without.Should().NotContain("/FontFile3");
        with.Should().Contain("/FontFile3");
    }

    [Fact]
    public void Render_WithCustomFontThatIsNotAFont_ThrowsPdfRenderException()
    {
        var options = new PdfRenderOptions { CustomFonts = [[0x00, 0x01]] };

        var act = () => PdfRenderer.Render(MultiPage(1), options: options);

        act.Should().Throw<PdfRenderException>().WithMessage("*CustomFonts[0]*");
    }

    /// <summary>An image wider than MaxImageDimension is scaled down before it is embedded: the native engine refused the option.</summary>
    [Fact]
    public void Render_WithMaxImageDimension_EmbedsTheImageNoLargerThanThat()
    {
        var png = Pragmatic.Imaging.QrCode.GeneratePng("max image dimension", moduleSize: 20, margin: 1);
        var model = new DocumentBuilder().Page(p => p.Image("resource:qr", width: 40)).Build();
        var resources = new PdfResources { ["qr"] = png };

        var full = ImageWidth(PdfRenderer.Render(model, resources));
        var capped = ImageWidth(PdfRenderer.Render(model, resources, new PdfRenderOptions { MaxImageDimension = 100 }));

        full.Should().BeGreaterThan(100, "the code is drawn at its own size without the option");
        capped.Should().Be(100);
    }

    /// <summary>A document rendered encrypted opens in PdfPig with the user password, with its text, and not without one.</summary>
    [Fact]
    public void Render_WithEncryption_WritesAFileOnlyThePasswordOpens()
    {
        var encryption = new Pragmatic.Pdf.PdfEncryption { OwnerPassword = "owner", UserPassword = "user", Permissions = Pragmatic.Pdf.PdfPermissions.Print };

        var pdf = PdfRenderer.Render(MultiPage(2), options: new PdfRenderOptions { Encryption = encryption });

        using (var pig = UglyToad.PdfPig.PdfDocument.Open(pdf, new UglyToad.PdfPig.ParsingOptions { Password = "user" }))
        {
            pig.IsEncrypted.Should().BeTrue();
            pig.GetPage(2).Text.Should().Contain("Page 2");
        }

        var act = () => UglyToad.PdfPig.PdfDocument.Open(pdf).Dispose();
        act.Should().Throw<Exception>();
        var opened = Pragmatic.Pdf.PdfDocument.Open(pdf, new Pragmatic.Pdf.PdfOpenOptions { Password = "user" });
        opened.IsSuccess.Should().BeTrue();
        opened.Value.Permissions.Should().Be(Pragmatic.Pdf.PdfPermissions.Print);
    }

    [Fact]
    public void Render_WithAnEmptyOwnerPassword_Throws()
    {
        var act = () => PdfRenderer.Render(MultiPage(1), options: new PdfRenderOptions { Encryption = new Pragmatic.Pdf.PdfEncryption { OwnerPassword = "" } });

        act.Should().Throw<ArgumentException>();
    }

    private static int ImageWidth(byte[] pdf)
    {
        var match = System.Text.RegularExpressions.Regex.Match(System.Text.Encoding.Latin1.GetString(pdf), @"/Subtype\s*/Image[^>]*?/Width\s+(\d+)|/Width\s+(\d+)[^>]*?/Subtype\s*/Image");
        match.Success.Should().BeTrue("the page embeds an image");
        return int.Parse(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
    }
}
