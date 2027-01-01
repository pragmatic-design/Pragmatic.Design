using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Redaction.RedactionFiles;

namespace Pragmatic.Pdf.Tests.Redaction;

/// <summary>
///     What a redaction does beyond the page content: annotations and form fields over an area removed, the marks themselves
///     removed, and on request the metadata, the JavaScript and the attachments.
/// </summary>
public class RedactionDocumentTests
{
    private static readonly PdfRectangle Area = new(100, 290, 320, 330);

    private static PdfDictionary Widget(PdfDocumentWriter writer, string name, string value, double x, double y)
        => new PdfDictionary()
            .Set("Type", "Annot").Set("Subtype", "Widget").Set("FT", "Tx")
            .SetText("T", name).SetText("V", value)
            .Set("Rect", PdfArray.OfNumbers(x, y, x + 200, y + 20))
            .Set("F", 4);

    // Two text fields, one under the area, and a note over it.
    private static byte[] Form() => Build(writer =>
    {
        var secret = writer.File.Write(Widget(writer, "ssn", "123-45-6789", 110, 300));
        var kept = writer.File.Write(Widget(writer, "city", "Rome", 110, 500));
        var note = writer.File.Write(new PdfDictionary().Set("Type", "Annot").Set("Subtype", "Text")
            .Set("Rect", PdfArray.OfNumbers(300, 310, 320, 330)).SetText("Contents", "see the number"));
        var annots = new PdfArray().Add(secret).Add(kept).Add(note);
        Page(writer, new PdfDictionary(), "", annots: annots);
        writer.Catalog.Set("AcroForm", new PdfDictionary().Set("Fields", new PdfArray().Add(secret).Add(kept)));
    });

    [Fact]
    public void A_field_and_an_annotation_over_an_area_are_removed_with_the_value()
    {
        var document = Open(Form());

        var report = Redact(document, new PdfRedactionArea(1, Area));

        Assert.Equal(2, report.Annotations);
        Assert.Equal(1, report.Fields);
        var field = Assert.Single(Ok(document.ReadFields()));
        Assert.Equal("city", field.Name);
        Assert.Equal(["Widget"], Ok(document.ReadAnnotations()).Select(a => a.Subtype));
        var saved = Ok(document.Save());
        Assert.DoesNotContain("123-45-6789", AllText(saved), StringComparison.Ordinal);
    }

    [Fact]
    public void The_marks_are_removed_once_applied()
    {
        var document = Open(Form());
        Ok(document.MarkRedactions([new PdfRedactionArea(1, new PdfRectangle(400, 700, 500, 750))]));
        Assert.Contains("Redact", Ok(document.ReadAnnotations()).Select(a => a.Subtype));

        var report = Applied(document.ApplyRedactions());

        Assert.Equal(1, report.Areas);
        Assert.DoesNotContain("Redact", Ok(document.ReadAnnotations()).Select(a => a.Subtype));
        Assert.Equal(2, Ok(document.ReadFields()).Count);
    }

    [Fact]
    public void A_mark_another_tool_made_is_applied_with_its_quadrilaterals()
    {
        // As Acrobat writes one: a rectangle around two quadrilaterals, an interior colour, no appearance of ours.
        var pdf = Build(writer =>
        {
            var fonts = new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", Font(writer, "Courier")));
            var mark = new PdfDictionary().Set("Type", "Annot").Set("Subtype", "Redact")
                .Set("Rect", PdfArray.OfNumbers(100, 600, 300, 720))
                .Set("QuadPoints", PdfArray.OfNumbers(100, 712, 136, 712, 100, 695, 136, 695, 100, 612, 136, 612, 100, 595, 136, 595))
                .Set("IC", PdfArray.OfNumbers(0, 0, 0));
            Page(writer, fonts, "BT /F1 10 Tf 100 700 Td (AAAAAA middle) Tj 0 -100 Td (BBBBBB end) Tj ET BT /F1 10 Tf 100 650 Td (between) Tj ET", annots: new PdfArray().Add(writer.File.Write(mark)));
        });
        var document = Open(pdf);

        var report = Applied(document.ApplyRedactions());

        Assert.Equal(2, report.Areas);
        Assert.Equal("middleendbetween", Characters(document, 1));
    }

    [Fact]
    public void Sanitising_removes_the_metadata_the_javascript_and_the_attachments()
    {
        var pdf = Build(writer =>
        {
            Page(writer, new PdfDictionary(), "");
            var file = writer.File.WriteStream(new PdfDictionary().Set("Type", "EmbeddedFile"), "secret attachment"u8);
            var spec = writer.File.Write(new PdfDictionary().Set("Type", "Filespec").SetText("F", "a.txt").Set("EF", new PdfDictionary().Set("F", file)));
            var script = new PdfDictionary().Set("S", "JavaScript").SetText("JS", "app.alert('hi')");
            writer.Catalog
                .Set("OpenAction", script)
                .Set("Names", new PdfDictionary()
                    .Set("EmbeddedFiles", new PdfDictionary().Set("Names", new PdfArray().Add(PdfString.FromText("a.txt")).Add(spec)))
                    .Set("JavaScript", new PdfDictionary().Set("Names", new PdfArray().Add(PdfString.FromText("init")).Add(writer.File.Write(script)))));
        }, info: new PdfDictionary().SetText("Author", "Jane Doe"));
        var document = Open(pdf);
        Assert.Single(Ok(document.ReadAttachments()));

        Applied(document.ApplyRedactions(new PdfRedactionOptions { RemoveMetadata = true, RemoveJavaScript = true, RemoveAttachments = true }));

        Assert.Empty(Ok(document.ReadAttachments()));
        var reader = PdfDocumentReader.Open(Ok(document.Save()));
        Assert.Null(reader.Catalog["OpenAction"]);
        Assert.Null((reader.Resolve(reader.Catalog["Names"]) as PdfDictionary)?["JavaScript"]);
        Assert.Null(reader.Info?["Author"]);
    }

    [Fact]
    public void A_layer_hidden_on_opening_leaves_the_file_when_asked()
    {
        // A layer off in the default configuration: nothing draws it, and any tool still reads it.
        byte[] Layered() => Build(writer =>
        {
            var layer = writer.File.Write(new PdfDictionary().Set("Type", "OCG").SetText("Name", "Draft"));
            var note = writer.File.Write(new PdfDictionary().Set("Type", "Annot").Set("Subtype", "Text")
                .Set("Rect", PdfArray.OfNumbers(500, 700, 520, 720)).SetText("Contents", "draft note").Set("OC", layer));
            var resources = new PdfDictionary()
                .Set("Font", new PdfDictionary().Set("F1", Font(writer, "Courier")))
                .Set("Properties", new PdfDictionary().Set("L1", layer));
            Page(writer, resources, "BT /F1 10 Tf 100 700 Td (shown) Tj ET /OC /L1 BDC BT /F1 10 Tf 100 600 Td (DRAFT) Tj ET 0 0 1 rg 100 500 50 50 re f EMC",
                annots: new PdfArray().Add(note));
            writer.Catalog.Set("OCProperties", new PdfDictionary()
                .Set("OCGs", new PdfArray().Add(layer))
                .Set("D", new PdfDictionary().Set("OFF", new PdfArray().Add(layer))));
        });
        var kept = Open(Layered());
        Applied(kept.ApplyRedactions());
        Assert.Equal("shownDRAFT", Characters(kept, 1));

        var document = Open(Layered());
        var report = Applied(document.ApplyRedactions(new PdfRedactionOptions { RemoveHiddenLayers = true }));

        Assert.Equal("shown", Characters(document, 1));
        Assert.Equal(1, report.Annotations);
        Assert.Empty(Ok(document.ReadAnnotations()));
    }

    [Fact]
    public void Nothing_asked_leaves_the_javascript_and_the_attachments()
    {
        var pdf = Build(writer =>
        {
            Page(writer, new PdfDictionary(), "");
            writer.Catalog.Set("OpenAction", new PdfDictionary().Set("S", "JavaScript").SetText("JS", "app.alert('hi')"));
        });
        var document = Open(pdf);

        Applied(document.ApplyRedactions());

        Assert.NotNull(PdfDocumentReader.Open(Ok(document.Save())).Catalog["OpenAction"]);
    }
}
