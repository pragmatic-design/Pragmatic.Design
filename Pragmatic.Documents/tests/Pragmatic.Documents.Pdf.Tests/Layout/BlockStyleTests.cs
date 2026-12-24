using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     The box of a block, through an independent reader: margins move it in and down and collapse,
///     padding, border and background frame it on every page it spans, the line height scales the
///     pitch, and a page field in the body takes the room of its digits.
/// </summary>
public class BlockStyleTests
{
    private static readonly ManagedPdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero) };

    private const double ContentLeft = 25 * 72 / 25.4;

    private static double Mm(double mm) => mm * 72 / 25.4;

    [Fact]
    public void Margins_move_a_block_in_and_down_and_collapse_with_the_next()
    {
        static DocumentModel Document(NodeStyle? second, NodeStyle? third) => new DocumentBuilder().Page(p =>
        {
            p.Paragraph(new TextNode { Content = "Plain" });
            p.Add(new ParagraphNode { Style = second, Children = [new TextNode { Content = "Moved" }] });
            p.Add(new ParagraphNode { Style = third, Children = [new TextNode { Content = "Third" }] });
        }).Build();

        using var plain = PdfDocument.Open(ManagedPdfRenderer.Render(Document(null, null), Fixed));
        using var styled = PdfDocument.Open(ManagedPdfRenderer.Render(Document(
            new NodeStyle { MarginLeft = 20, MarginTop = 30, MarginBottom = 30 },
            new NodeStyle { MarginTop = 10 }), Fixed));

        var moved = Word(styled, "Moved");
        Assert.InRange(moved.BoundingBox.Left, ContentLeft + Mm(20) - 0.5, ContentLeft + Mm(20) + 0.5);

        // The top margin replaces the paragraph spacing (1.2 em); the bottom one collapses with the next's top.
        var defaultGap = 11 * 1.2;
        var plainDown = Word(plain, "Plain").BoundingBox.Bottom - Word(plain, "Moved").BoundingBox.Bottom;
        var styledDown = Word(styled, "Plain").BoundingBox.Bottom - moved.BoundingBox.Bottom;
        Assert.InRange(styledDown - plainDown, Mm(30) - defaultGap - 0.5, Mm(30) - defaultGap + 0.5);

        var plainNext = Word(plain, "Moved").BoundingBox.Bottom - Word(plain, "Third").BoundingBox.Bottom;
        var styledNext = moved.BoundingBox.Bottom - Word(styled, "Third").BoundingBox.Bottom;
        Assert.InRange(styledNext - plainNext, Mm(30) - defaultGap - 0.5, Mm(30) - defaultGap + 0.5);
    }

    [Fact]
    public void A_frame_is_painted_under_and_around_the_text()
    {
        var model = new DocumentBuilder().Page(p => p.Add(new ParagraphNode
        {
            Style = new NodeStyle
            {
                BackgroundColor = "#FFEEAA", BorderWidth = 0.5, BorderColor = "#C00000", MarginLeft = 5,
                PaddingTop = 3, PaddingBottom = 3, PaddingLeft = 3, PaddingRight = 3,
            },
            Children = [new TextNode { Content = "Framed" }],
        })).Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        var page = document.GetPage(1);
        var word = Assert.Single(page.GetWords());
        Assert.InRange(word.BoundingBox.Left, ContentLeft + Mm(5 + 0.5 + 3) - 0.5, ContentLeft + Mm(5 + 0.5 + 3) + 0.5);

        var fill = Assert.Single(page.Paths, path => path.IsFilled && IsColor(path.FillColor, 0xFFEEAA));
        var box = fill.GetBoundingRectangle()!.Value;
        Assert.InRange(box.Left, ContentLeft + Mm(5) - 0.5, ContentLeft + Mm(5) + 0.5);
        Assert.True(box.Right - word.BoundingBox.Right >= Mm(3), "padding on the right");
        Assert.True(box.Top - word.BoundingBox.Top >= Mm(3), "padding above");
        Assert.True(word.BoundingBox.Bottom - box.Bottom >= Mm(3), "padding below");

        var stroke = Assert.Single(page.Paths, path => path.IsStroked && IsColor(path.StrokeColor, 0xC00000));
        var border = stroke.GetBoundingRectangle()!.Value;
        Assert.InRange(border.Left, box.Left, box.Left + Mm(0.5));
        Assert.InRange(border.Top, box.Top - Mm(0.5), box.Top);
    }

    [Fact]
    public void A_framed_block_broken_across_pages_has_a_frame_on_each()
    {
        var text = string.Join(" ", Enumerable.Repeat("The quick brown fox jumps over the lazy dog.", 120));
        var model = new DocumentBuilder().Page(p => p.Add(new ParagraphNode
        {
            Style = new NodeStyle { BackgroundColor = "#EEEEFF", PaddingTop = 2, PaddingBottom = 2 },
            Children = [new TextNode { Content = text }],
        })).Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        Assert.True(document.NumberOfPages >= 2, $"{document.NumberOfPages} pages");
        for (var n = 1; n <= document.NumberOfPages; n++)
        {
            var page = document.GetPage(n);
            var fill = Assert.Single(page.Paths, path => path.IsFilled && IsColor(path.FillColor, 0xEEEEFF));
            var box = fill.GetBoundingRectangle()!.Value;
            var words = page.GetWords().ToList();
            Assert.All(words, w => Assert.True(w.BoundingBox.Top <= box.Top + 0.01 && w.BoundingBox.Bottom >= box.Bottom - 0.01, $"'{w.Text}' outside the frame on page {n}"));
            Assert.True(box.Bottom >= 25 * 72 / 25.4 - 0.5, $"the frame on page {n} ends at {box.Bottom}");
        }
    }

    [Fact]
    public void Line_height_scales_the_pitch_between_lines()
    {
        static DocumentModel Document(double? lineHeight) => new DocumentBuilder().Page(p => p.Add(new ParagraphNode
        {
            Style = new NodeStyle { LineHeight = lineHeight },
            Children = [new TextNode { Content = string.Join(" ", Enumerable.Repeat("The quick brown fox jumps over the lazy dog.", 6)) }],
        })).Build();

        var single = Pitch(Document(null));
        var twice = Pitch(Document(2));
        Assert.InRange(twice, 2 * single - 0.5, 2 * single + 0.5);

        static double Pitch(DocumentModel model)
        {
            using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
            var baselines = document.GetPage(1).GetWords().Select(w => Math.Round(w.BoundingBox.Bottom, 2)).Distinct().OrderDescending().ToList();
            Assert.True(baselines.Count >= 3, $"{baselines.Count} lines");
            return baselines[0] - baselines[1];
        }
    }

    [Fact]
    public void A_page_field_in_the_body_takes_the_room_of_its_digits()
    {
        var model = new DocumentBuilder().Page(p => p.Paragraph(
            new TextNode { Content = "Page " }, new FieldNode { FieldType = FieldType.Page },
            new TextNode { Content = " of " }, new FieldNode { FieldType = FieldType.NumPages },
            new TextNode { Content = " in all" })).Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        var words = document.GetPage(1).GetWords().ToList();
        Assert.Equal(["Page", "1", "of", "1", "in", "all"], words.Select(w => w.Text));
        var space = words[2].BoundingBox.Left - words[0].BoundingBox.Right; // "Page" to "1": one space
        Assert.InRange(words[2].BoundingBox.Left - words[1].BoundingBox.Right, 0, space + 0.5); // "1" to "of": a space, no room left over
    }

    internal static bool IsColor(UglyToad.PdfPig.Graphics.Colors.IColor? color, int rgb)
    {
        if (color is null)
            return false;
        var (r, g, b) = color.ToRGBValues();
        return Math.Abs(r - ((rgb >> 16) & 0xFF) / 255.0) < 0.01 && Math.Abs(g - ((rgb >> 8) & 0xFF) / 255.0) < 0.01 && Math.Abs(b - (rgb & 0xFF) / 255.0) < 0.01;
    }

    private static Word Word(PdfDocument document, string text) => Assert.Single(document.GetPage(1).GetWords(), w => w.Text == text);
}
