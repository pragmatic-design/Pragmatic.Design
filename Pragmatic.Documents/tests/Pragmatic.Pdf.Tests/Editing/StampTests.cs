using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Tests.Reading;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Editing;

/// <summary>
///     Stamps on existing pages, found by PdfPig where their anchor says: running page numbers with the fields filled in, a
///     translucent turned watermark under the content, an image in a corner, a stamp on a turned page and on another producer's
///     file, and a second round of stamps that keeps the first.
/// </summary>
public class StampTests
{
    [Fact]
    public void Page_numbers_are_filled_in_per_page_where_the_anchor_says_and_the_text_stays()
    {
        var five = Sheets(5);
        var document = Open(five);
        Ok(document.Stamp([new PdfStamp { Text = "Page {page} of {pages}", Anchor = PdfStampAnchor.BottomCenter, Margin = 30, FontSize = 9 }]));
        var stamped = Ok(document.SaveIncremental());
        Assert.True(stamped.AsSpan().StartsWith(five));

        var texts = PageTexts(stamped);
        for (var n = 1; n <= 5; n++)
        {
            Assert.Contains($"Sheet {n} of A", texts[n - 1], StringComparison.Ordinal);
            Assert.Contains($"Page {n} of 5", texts[n - 1], StringComparison.Ordinal);
        }

        // Where it landed: 30 points up from the bottom, centred.
        using var pig = UglyToad.PdfPig.PdfDocument.Open(stamped);
        var page = pig.GetPage(3);
        var words = page.GetWords().Where(w => w.BoundingBox.Bottom < 60).ToList();
        Assert.Equal(["Page", "3", "of", "5"], words.Select(w => w.Text));
        Assert.All(words, w => Assert.InRange(w.BoundingBox.Bottom, 28, 36));
        var centre = (words.Min(w => w.BoundingBox.Left) + words.Max(w => w.BoundingBox.Right)) / 2;
        Assert.InRange(centre, page.Width / 2 - 3, page.Width / 2 + 3);
    }

    [Fact]
    public void A_watermark_goes_under_the_content_turned_translucent_and_shared_by_the_pages()
    {
        var document = Open(Sheets(2));
        Ok(document.Stamp([new PdfStamp { Text = "DRAFT", FontSize = 72, Color = PdfColor.Parse("#FF0000"), Opacity = 0.15, Rotation = 45, Anchor = PdfStampAnchor.Center, Underneath = true }]));
        var stamped = Ok(document.SaveIncremental());
        Assert.All(PageTexts(stamped), t => Assert.Contains("DRAFT", t, StringComparison.Ordinal));

        // The structure: the page's content starts with the stamp, drawn through a form with the opacity in its state.
        var reader = PdfDocumentReader.Open(stamped);
        var page = reader.Pages[0];
        var contents = Assert.IsType<PdfArray>(reader.Resolve(page.Dictionary["Contents"]));
        var first = Encoding.ASCII.GetString(Assert.IsType<PdfStream>(reader.Resolve(contents[0])).Decode().Span);
        Assert.Contains("/PragmaticStamp0 Do", first, StringComparison.Ordinal);
        var xobjects = reader.Get<PdfDictionary>(reader.Get<PdfDictionary>(page.Dictionary, "Resources"), "XObject")!;
        var form = Assert.IsType<PdfStream>(reader.Resolve(xobjects["PragmaticStamp0"]));
        var state = reader.Get<PdfDictionary>(reader.Get<PdfDictionary>(reader.Get<PdfDictionary>(form, "Resources"), "ExtGState"), "GS0")!;
        Assert.Equal(0.15, reader.Get<PdfNumber>(state, "ca")!.Value, 3);
        Assert.Contains("/GS0 gs", Encoding.ASCII.GetString(form.Decode().Span), StringComparison.Ordinal);

        // One form for both pages: the text has no page fields.
        var second = reader.Get<PdfDictionary>(reader.Get<PdfDictionary>(reader.Pages[1].Dictionary, "Resources"), "XObject")!;
        Assert.Equal(((PdfIndirect)xobjects["PragmaticStamp0"]!).Reference, ((PdfIndirect)second["PragmaticStamp0"]!).Reference);
    }

    [Fact]
    public void An_image_stamp_sits_in_the_corner_asked_at_the_width_asked()
    {
        var jpeg = ReaderTests.Bytes("big.jpg");
        var document = Open(Sheets(1));
        Ok(document.Stamp([new PdfStamp { Image = jpeg, ImageWidth = 50, Anchor = PdfStampAnchor.TopRight, Margin = 20 }]));
        var stamped = Ok(document.SaveIncremental());

        using var pig = UglyToad.PdfPig.PdfDocument.Open(stamped);
        var page = pig.GetPage(1);
        var image = Assert.Single(page.GetImages());
        Assert.Equal(50, image.BoundingBox.Width, 1);
        Assert.Equal(page.Width - 20, image.BoundingBox.Right, 1);
        Assert.Equal(page.Height - 20, image.BoundingBox.Top, 1);
        Assert.Equal(jpeg, image.RawBytes.ToArray()); // a JPEG is embedded as it is
    }

    [Fact]
    public void A_stamp_on_a_turned_page_follows_the_orientation_it_is_shown_in()
    {
        var document = Open(Sheets(1));
        document.RotatePages(90);
        Ok(document.Stamp([new PdfStamp { Text = "Rotated footer", Anchor = PdfStampAnchor.BottomCenter, Margin = 30 }]));
        var stamped = Ok(document.SaveIncremental());

        // PdfPig places letters as the page is shown. The control: the page's own text, at (72, 770) on the 595 × 842 page,
        // is shown turned 90° clockwise at (770, 595 - 72) on a page 842 wide.
        using var pig = UglyToad.PdfPig.PdfDocument.Open(stamped);
        var page = pig.GetPage(1);
        Assert.Equal(842, page.Width, 3);
        var sheet = page.Letters.First(l => l.Value == "S");
        Assert.Equal((770.0, 523.0), (Math.Round(sheet.StartBaseLine.X), Math.Round(sheet.StartBaseLine.Y)));

        // The footer, as shown: centred along the bottom, 30 points up.
        var words = page.GetWords().Where(w => w.Text is "Rotated" or "footer").ToList();
        Assert.Equal(2, words.Count);
        Assert.All(words, w => Assert.InRange(w.BoundingBox.Bottom, 28, 36));
        var centre = (words.Min(w => w.BoundingBox.Left) + words.Max(w => w.BoundingBox.Right)) / 2;
        Assert.InRange(centre, 842 / 2.0 - 3, 842 / 2.0 + 3);
    }

    [Fact]
    public void Another_producer_s_file_takes_stamps_on_the_pages_named_only()
    {
        var typst = ReaderTests.Bytes("typst-1000.pdf");
        var document = Open(typst);
        Ok(document.Stamp([new PdfStamp { Text = "Copy for {page}", Anchor = PdfStampAnchor.TopLeft, Pages = [1, 2] }]));
        var texts = PageTexts(Ok(document.SaveIncremental()));
        Assert.Contains("Copy for 1", texts[0], StringComparison.Ordinal);
        Assert.Contains("Copy for 2", texts[1], StringComparison.Ordinal);
        Assert.Equal(PageTexts(typst)[2], texts[2]);
    }

    [Fact]
    public void A_second_round_of_stamps_keeps_the_first()
    {
        var first = Open(Sheets(1));
        Ok(first.Stamp([new PdfStamp { Text = "First stamp", Anchor = PdfStampAnchor.TopCenter }]));
        var second = Open(Ok(first.SaveIncremental()));
        Ok(second.Stamp([new PdfStamp { Text = "Second stamp" }]));
        var text = PageTexts(Ok(second.Save()))[0];
        Assert.Contains("First stamp", text, StringComparison.Ordinal);
        Assert.Contains("Second stamp", text, StringComparison.Ordinal);
        Assert.Contains("Sheet 1 of A", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stamp_that_cannot_be_drawn_is_refused_and_changes_nothing()
    {
        var document = Open(Sheets(2));
        Assert.Throws<ArgumentException>(() => document.Stamp([]));
        Assert.Throws<ArgumentException>(() => document.Stamp([new PdfStamp()]));
        Assert.Throws<ArgumentException>(() => document.Stamp([new PdfStamp { Text = "ok" }, new PdfStamp { Image = "not an image"u8.ToArray() }]));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.Stamp([new PdfStamp { Text = "x", Pages = [3] }]));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.Stamp([new PdfStamp { Text = "x", Opacity = 2 }]));
        Assert.Equal(PageTexts(Sheets(2)), PageTexts(Ok(document.SaveIncremental())));
    }
}
