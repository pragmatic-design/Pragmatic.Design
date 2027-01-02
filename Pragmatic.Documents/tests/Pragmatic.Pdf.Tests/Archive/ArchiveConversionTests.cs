using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Tests.Archive;

/// <summary>
///     What a PDF/A-2b conversion refuses, naming the object, and what it keeps: each case one file written here with the one
///     thing that decides it. veraPDF validates the files it does convert, in the conformance suite.
/// </summary>
public class ArchiveConversionTests
{
    private static readonly PdfArchiveOptions Options = new() { Now = new DateTimeOffset(2027, 1, 2, 10, 0, 0, TimeSpan.Zero) };

    [Fact]
    public void A_file_withholding_permissions_and_opened_without_its_owner_password_is_blocked()
    {
        var document = PdfDocument.Open(Write(encrypted: true, permissions: PdfPermissions.Print), new PdfOpenOptions { Password = "user" }).Value;

        var report = document.ConvertToPdfA2b(Options).Value;

        Assert.Null(report.File);
        Assert.Contains(report.Blocked, b => b.StartsWith("The file is encrypted", StringComparison.Ordinal));
    }

    [Fact]
    public void A_file_opened_with_its_owner_password_is_written_plain()
    {
        var document = PdfDocument.Open(Write(encrypted: true, permissions: PdfPermissions.Print), new PdfOpenOptions { Password = "owner" }).Value;

        var report = document.ConvertToPdfA2b(Options).Value;

        Assert.True(report.Converted, string.Join("\n", report.Blocked));
        Assert.Contains("Removed the encryption: PDF/A allows none.", report.Changed);
        Assert.False(PdfDocumentReader.Open(report.File!).IsEncrypted);
    }

    [Fact]
    public void Cmyk_with_the_srgb_intent_is_blocked_and_converts_with_a_cmyk_intent()
    {
        var pdf = Write(content: "0 1 1 0 k 72 72 100 100 re f");

        var blocked = PdfDocument.Open(pdf).Value.ConvertToPdfA2b(Options).Value;
        var withPress = PdfDocument.Open(pdf).Value.ConvertToPdfA2b(Options with { OutputIntent = new PdfOutputIntent { Profile = PressProfile(), Identifier = "Test CMYK" } }).Value;

        Assert.Equal(["Page 1 paints in DeviceCMYK, and the output intent is an RGB one: give the conversion a CMYK output intent, or convert the colours."], blocked.Blocked);
        Assert.True(withPress.Converted, string.Join("\n", withPress.Blocked));
        var reader = PdfDocumentReader.Open(withPress.File!);
        var intent = (PdfDictionary)reader.Resolve(reader.Get<PdfArray>(reader.Catalog, "OutputIntents")![0])!;
        Assert.Equal("GTS_PDFA1", reader.Get<PdfName>(intent, "S")!.Value);
        Assert.Equal(4, reader.Get<PdfNumber>(reader.Get<PdfStream>(intent, "DestOutputProfile"), "N")!.Value);
    }

    [Fact]
    public void A_cmyk_space_in_the_resources_or_through_an_alternate_counts_too()
    {
        var separation = Write(content: "/CS0 cs 1 scn 72 72 100 100 re f",
            resources: "<< /ColorSpace << /CS0 [/Separation /Gold /DeviceCMYK << /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [0 0.2 0.6 0.2] /N 1 >>] >> >>");
        var covered = Write(content: "0 1 1 0 k 72 72 100 100 re f",
            resources: "<< /ColorSpace << /DefaultCMYK [/ICCBased 99 0 R] >> >>");

        Assert.Single(PdfDocument.Open(separation).Value.ConvertToPdfA2b(Options).Value.Blocked);
        Assert.DoesNotContain(PdfDocument.Open(covered).Value.ConvertToPdfA2b(Options).Value.Blocked, b => b.Contains("DeviceCMYK", StringComparison.Ordinal));
    }

    [Fact]
    public void Annotations_of_a_forbidden_kind_or_with_no_appearance_are_named()
    {
        var pdf = Write(annotations: ["<< /Type /Annot /Subtype /Sound /Rect [0 0 10 10] >>", "<< /Type /Annot /Subtype /Square /Rect [0 0 10 10] >>"]);

        var report = PdfDocument.Open(pdf).Value.ConvertToPdfA2b(Options).Value;

        Assert.Null(report.File);
        Assert.Equal(
        [
            "The Sound annotation (page 1) is of a kind PDF/A forbids.",
            "The Square annotation (page 1) has no appearance: PDF/A asks each to carry the one it is shown with.",
        ], report.Blocked);
    }

    [Fact]
    public void Embedded_files_are_blocked_and_a_composite_font_not_embedded_is_named()
    {
        var pdf = Write(embeddedFile: true, font: "<< /Type /Font /Subtype /Type0 /BaseFont /MSGothic /Encoding /Identity-H /DescendantFonts [<< /Type /Font /Subtype /CIDFontType2 /BaseFont /MSGothic /FontDescriptor << /Type /FontDescriptor /FontName /MSGothic /Flags 4 >> >>] >>");

        var report = PdfDocument.Open(pdf).Value.ConvertToPdfA2b(Options).Value;

        Assert.Contains(report.Blocked, b => b.StartsWith("The file embeds files", StringComparison.Ordinal));
        Assert.Contains(report.Blocked, b => b.StartsWith("The font 'MSGothic' (object ", StringComparison.Ordinal) && b.Contains("composite font", StringComparison.Ordinal));
    }

    [Fact]
    public void A_pdfa_intent_the_file_has_is_kept()
    {
        var pdf = Write(intent: true);

        var report = PdfDocument.Open(pdf).Value.ConvertToPdfA2b(Options).Value;

        Assert.True(report.Converted, string.Join("\n", report.Blocked));
        Assert.DoesNotContain(report.Changed, c => c.StartsWith("Added the output intent", StringComparison.Ordinal));
        var reader = PdfDocumentReader.Open(report.File!);
        var intent = (PdfDictionary)reader.Resolve(reader.Get<PdfArray>(reader.Catalog, "OutputIntents")![0])!;
        Assert.Equal("Kept", PdfTextString.Decode(reader.Get<PdfString>(intent, "OutputConditionIdentifier")!.Bytes.Span));
    }

    private static byte[] PressProfile()
        => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "cmyk-press.icc"));

    private static byte[] Write(bool encrypted = false, PdfPermissions permissions = PdfPermissions.All, string content = "0.5 g 72 72 100 100 re f", string? resources = null, string[]? annotations = null,
        bool embeddedFile = false, string? font = null, bool intent = false)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            if (encrypted)
                writer.File.UseStandardEncryption(new PdfEncryption { UserPassword = "user", OwnerPassword = "owner", Permissions = permissions });
            var page = new PdfDictionary()
                .Set("MediaBox", PdfArray.OfNumbers(0, 0, 595.276, 841.89))
                .Set("Contents", writer.File.WriteStream(new PdfDictionary(), Encoding.ASCII.GetBytes(content)));
            var resourceDictionary = resources is null ? new PdfDictionary() : Parse(resources);
            if (font is not null)
                resourceDictionary.Set("Font", new PdfDictionary().Set("F1", writer.File.Write(Parse(font))));
            page.Set("Resources", resourceDictionary);
            if (annotations is not null)
            {
                var list = new PdfArray();
                foreach (var annotation in annotations)
                    list.Add(Parse(annotation));
                page.Set("Annots", list);
            }

            writer.AddPage(page);
            if (embeddedFile)
            {
                var file = writer.File.WriteStream(new PdfDictionary().Set("Type", "EmbeddedFile"), "a,b"u8);
                var specification = new PdfDictionary().Set("Type", "Filespec").SetText("F", "a.csv").Set("EF", new PdfDictionary().Set("F", file));
                writer.Catalog.Set("Names", new PdfDictionary().Set("EmbeddedFiles", new PdfDictionary().Set("Names", new PdfArray().Add(PdfString.FromText("a.csv")).Add(specification))));
            }

            if (intent)
            {
                var profile = writer.File.WriteStream(new PdfDictionary().Set("N", 3), Pragmatic.Pdf.Archive.SrgbProfile.Bytes);
                writer.Catalog.Set("OutputIntents", new PdfArray().Add(new PdfDictionary()
                    .Set("Type", "OutputIntent").Set("S", "GTS_PDFA1").SetText("OutputConditionIdentifier", "Kept").Set("DestOutputProfile", profile)));
            }

            writer.Finish(new PdfDictionary().SetText("Title", "Archive"));
        }

        return output.ToArray();
    }

    private static PdfDictionary Parse(string dictionary)
    {
        var position = 0;
        return (PdfDictionary)new PdfObjectParser(Encoding.ASCII.GetBytes(dictionary), null).Parse(ref position);
    }
}
