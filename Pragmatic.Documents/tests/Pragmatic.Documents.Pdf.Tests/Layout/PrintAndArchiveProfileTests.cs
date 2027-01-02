using System.Text;
using System.Xml.Linq;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     PDF/X-4, PDF/A-1b and PDF/A-4 on render: the header, the boxes, the output intent and the metadata each profile
///     declares, and what each refuses before anything is written.
/// </summary>
public class PrintAndArchiveProfileTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly XNamespace PdfAId = "http://www.aiim.org/pdfa/ns/id/";
    private static readonly XNamespace PdfXId = "http://www.npes.org/pdfx/ns/id/";

    internal static byte[] PressProfile => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "cmyk-press.icc"));

    internal static PdfOutputIntent Press => new() { Profile = PressProfile, Identifier = "Test CMYK", Condition = "A CMYK press profile written for tests" };

    private static PdfRenderOptions Options(PdfConformance conformance) => new()
    {
        Now = Noon, PreferPackagedFonts = true, Conformance = conformance,
        OutputIntent = conformance == PdfConformance.PdfX4 ? Press : null,
    };

    /// <summary>RGB, grey, CMYK and spot colours on one page, with a 3 mm bleed.</summary>
    private static DocumentModel Print() => new()
    {
        Title = "Print", Bleed = 3, Language = "en-GB",
        Pages =
        [
            new DocumentPage
            {
                Content =
                [
                    new ParagraphNode { Style = new NodeStyle { Color = "#1060C0" }, Children = [new TextNode { Content = "RGB text" }] },
                    new ParagraphNode { Style = new NodeStyle { Color = "#808080" }, Children = [new TextNode { Content = "Grey text" }] },
                    new ParagraphNode { Style = new NodeStyle { BackgroundColor = "cmyk(0, 0, 1, 0)" }, Children = [new TextNode { Content = "Yellow ink" }] },
                    new ParagraphNode { Style = new NodeStyle { BackgroundColor = "spot(Gold, 1, cmyk(0, 0.2, 0.6, 0.2))" }, Children = [new TextNode { Content = "Gold" }] },
                    new ImageNode { Source = "resource:png", Width = 30 },
                ],
            },
        ],
    };

    [Fact]
    public void A_pdfx4_file_has_the_press_intent_trim_and_bleed_boxes_and_its_identification()
    {
        var pdf = PdfRenderer.Render(Print(), PngResources, Options(PdfConformance.PdfX4));

        Assert.StartsWith("%PDF-1.6", Encoding.ASCII.GetString(pdf, 0, 8), StringComparison.Ordinal);
        var reader = PdfDocumentReader.Open(pdf);
        var intent = Assert.IsType<PdfDictionary>(reader.Resolve(Assert.Single(Items(reader.Get<PdfArray>(reader.Catalog, "OutputIntents")!))));
        Assert.Equal("GTS_PDFX", reader.Get<PdfName>(intent, "S")!.Value);
        Assert.Equal("Test CMYK", Text(reader.Get<PdfString>(intent, "OutputConditionIdentifier")));
        var profile = Assert.IsType<PdfStream>(reader.Resolve(intent["DestOutputProfile"]));
        Assert.Equal(4, reader.Get<PdfNumber>(profile, "N")!.Value);
        Assert.Equal(PressProfile, profile.Decode().ToArray());

        // A4 is 595.28 × 841.89 pt; 3 mm is 8.5 pt.
        var page = reader.Pages[0].Dictionary;
        Assert.Equal([0, 0, 595.28, 841.89], Box(reader, page, "TrimBox"));
        Assert.Equal([-8.5, -8.5, 603.78, 850.39], Box(reader, page, "BleedBox"));
        Assert.Equal([-8.5, -8.5, 603.78, 850.39], Box(reader, page, "MediaBox"));

        var info = reader.Get<PdfDictionary>(reader.Trailer, "Info")!;
        Assert.Equal("False", reader.Get<PdfName>(info, "Trapped")!.Value);
        Assert.Equal("PDF/X-4", Text(reader.Get<PdfString>(info, "GTS_PDFXVersion")));
        Assert.Equal("D:20261227120000Z", Text(reader.Get<PdfString>(info, "ModDate")));
        var xmp = Xmp(reader);
        Assert.Equal("PDF/X-4", xmp.Descendants(PdfXId + "GTS_PDFXVersion").Single().Value);
        Assert.Empty(xmp.Descendants(PdfAId + "part"));
    }

    [Fact]
    public void A_pdfx4_file_breaks_none_of_the_rules_its_structure_shows()
    {
        var pdf = PdfRenderer.Render(Print(), PngResources, Options(PdfConformance.PdfX4));

        Assert.Empty(PdfX4Check.Violations(pdf));
    }

    /// <summary>The control: the same document without PDF/X, which the check must find wanting on every count it reads.</summary>
    [Fact]
    public void The_check_finds_what_a_file_without_pdfx_lacks()
    {
        var violations = PdfX4Check.Violations(PdfRenderer.Render(Print() with { Bleed = 0 }, PngResources, Options(PdfConformance.None)));

        Assert.Contains(violations, v => v.Contains("output intents", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("GTS_PDFXVersion", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("Trapped", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("neither a TrimBox", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("rg or RG", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("DeviceRGB", StringComparison.Ordinal) && v.StartsWith("An object", StringComparison.Ordinal));
    }

    private static PdfResources PngResources => new() { ["png"] = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "interlaced.png")) };

    [Fact]
    public void Under_pdfx4_rgb_is_icc_based_srgb_and_grey_is_black_ink_alone()
    {
        var pdf = PdfRenderer.Render(Print(), PngResources, Options(PdfConformance.PdfX4));

        var reader = PdfDocumentReader.Open(pdf);
        var resources = reader.Resolve(reader.Pages[0].Attribute("Resources")) as PdfDictionary;
        var srgb = Assert.IsType<PdfArray>(reader.Resolve(reader.Get<PdfDictionary>(resources, "ColorSpace")!["sRGB"]));
        Assert.Equal("ICCBased", Assert.IsType<PdfName>(srgb[0]).Value);
        Assert.Equal(3, reader.Get<PdfNumber>(Assert.IsType<PdfStream>(reader.Resolve(srgb[1])), "N")!.Value);

        var content = PrintColourTests.Content(reader);
        // #1060C0 is 16/255, 96/255, 192/255.
        Assert.Matches(@"/sRGB cs\n0\.06\d* 0\.37\d* 0\.75\d* scn", content);
        Assert.Contains("0.502 g", content, StringComparison.Ordinal);
        Assert.Contains("0 0 1 0 k", content, StringComparison.Ordinal);
        Assert.DoesNotContain(" rg\n", content, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_pdfx_a_page_with_no_bleed_has_no_trim_box_and_one_with_a_bleed_has_both()
    {
        var plain = PdfDocumentReader.Open(PdfRenderer.Render(Print() with { Bleed = 0 }, PngResources, Options(PdfConformance.None)));
        Assert.Null(plain.Pages[0].Dictionary["TrimBox"]);

        var bled = PdfDocumentReader.Open(PdfRenderer.Render(Print(), PngResources, Options(PdfConformance.None)));
        Assert.Equal([0, 0, 595.28, 841.89], Box(bled, bled.Pages[0].Dictionary, "TrimBox"));
    }

    [Fact]
    public void What_pdfx4_needs_is_asked_for_before_anything_is_written()
    {
        var model = Print();
        Assert.Contains("OutputIntent", Refusal(model, Options(PdfConformance.PdfX4) with { OutputIntent = null }), StringComparison.Ordinal);
        Assert.Contains("title", Refusal(model with { Title = null }, Options(PdfConformance.PdfX4)), StringComparison.Ordinal);
        Assert.Contains("CMYK output", Refusal(model, Options(PdfConformance.PdfX4) with { OutputIntent = Press with { Profile = new byte[200] } }), StringComparison.Ordinal);
        Assert.Contains("PDF/X-4", Refusal(model, Options(PdfConformance.PdfA2b) with { OutputIntent = Press }), StringComparison.Ordinal);
        Assert.Contains("encrypted", Refusal(model, Options(PdfConformance.PdfX4) with { Encryption = new PdfEncryption { OwnerPassword = "owner" } }), StringComparison.Ordinal);
        Assert.Contains("embedded files", Refusal(model, Options(PdfConformance.PdfX4) with { Attachments = [Attachment] }), StringComparison.Ordinal);
        Assert.Contains("mm", Refusal(model with { Bleed = -1 }, Options(PdfConformance.None)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_pdfa1b_file_is_pdf_14_without_object_streams_and_declares_part_1()
    {
        var model = new DocumentBuilder().Title("Archival").Author("Pragmatic").Page(p => p.Heading("Part one", 1)).Build() with { Language = "en-GB", CreatedDate = Noon };
        var pdf = PdfRenderer.Render(model, options: Options(PdfConformance.PdfA1b));

        var text = Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF-1.4", text, StringComparison.Ordinal);
        Assert.DoesNotContain("/ObjStm", text, StringComparison.Ordinal);
        Assert.Contains("\nxref\n", text, StringComparison.Ordinal);
        var xmp = Xmp(PdfDocumentReader.Open(pdf));
        Assert.Equal("1", xmp.Descendants(PdfAId + "part").Single().Value);
        Assert.Equal("B", xmp.Descendants(PdfAId + "conformance").Single().Value);
    }

    [Fact]
    public void Pdfa1b_refuses_transparency_and_attachments()
    {
        var model = new DocumentBuilder().Page(p => p.Heading("Refused", 1)).Build();
        var translucent = model with { Watermark = new Watermark { Text = "DRAFT", Opacity = 0.3 } };
        var withAlpha = new DocumentBuilder().Page(p => p.Image("resource:png", width: 30)).Build();
        var png = new PdfResources { ["png"] = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "interlaced.png")) };

        Assert.Contains("transparency", Refusal(translucent, Options(PdfConformance.PdfA1b)), StringComparison.Ordinal);
        Assert.Contains("alpha", Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(withAlpha, png, Options(PdfConformance.PdfA1b))).Message, StringComparison.Ordinal);
        Assert.Contains("PDF/A-3b", Refusal(model, Options(PdfConformance.PdfA1b) with { Attachments = [Attachment] }), StringComparison.Ordinal);
        Assert.NotEmpty(PdfRenderer.Render(translucent, options: Options(PdfConformance.PdfA2b)));
    }

    [Fact]
    public void A_pdfa4_file_is_pdf_20_declares_the_revision_and_keeps_its_metadata_in_xmp()
    {
        var model = new DocumentBuilder().Title("Archival").Page(p => p.Heading("Part four", 1)).Build() with { CreatedDate = Noon };
        var pdf = PdfRenderer.Render(model, options: Options(PdfConformance.PdfA4) with { Attachments = [Attachment] });

        Assert.StartsWith("%PDF-2.0", Encoding.ASCII.GetString(pdf, 0, 8), StringComparison.Ordinal);
        var reader = PdfDocumentReader.Open(pdf);
        Assert.Null(reader.Trailer["Info"]);
        var xmp = Xmp(reader);
        Assert.Equal("4", xmp.Descendants(PdfAId + "part").Single().Value);
        Assert.Equal("2020", xmp.Descendants(PdfAId + "rev").Single().Value);
        Assert.Empty(xmp.Descendants(PdfAId + "conformance"));
        Assert.Contains("Archival", xmp.ToString(), StringComparison.Ordinal);
    }

    private static readonly PdfAttachment Attachment = new() { FileName = "data.csv", Content = "a,b\n1,2\n"u8.ToArray(), MimeType = "text/csv", Relationship = PdfAttachmentRelationship.Source };

    private static string Refusal(DocumentModel model, PdfRenderOptions options)
        => Assert.Throws<PdfRenderException>(() => PdfRenderer.Render(model, PngResources, options)).Message;

    private static XDocument Xmp(PdfDocumentReader reader)
        => XDocument.Parse(Encoding.UTF8.GetString(Assert.IsType<PdfStream>(reader.Resolve(reader.Catalog["Metadata"])).Decode().Span).TrimStart('﻿'));

    private static string Text(PdfString? value) => Encoding.Latin1.GetString(Assert.IsType<PdfString>(value).Bytes.Span);

    private static IEnumerable<PdfObject> Items(PdfArray array) => Enumerable.Range(0, array.Count).Select(i => array[i]);

    private static double[] Box(PdfDocumentReader reader, PdfDictionary page, string key)
    {
        var box = reader.Get<PdfArray>(page, key)!;
        return [.. Items(box).Select(n => Math.Round(Assert.IsType<PdfNumber>(reader.Resolve(n)).Value, 2))];
    }
}
