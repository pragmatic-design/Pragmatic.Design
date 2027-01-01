using System.Globalization;
using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout;
using UglyToad.PdfPig;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     Pagination control, read back by PdfPig: which page each line of a block lands on. Each case first finds the spacer
///     that puts the block where the rule matters (so many of its lines left at the foot of the page), so the split the rule
///     changes happens on every run; then checks the control, without the rule, splits there.
/// </summary>
public class PaginationTests
{
    private static readonly ManagedPdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero) };
    private static readonly Margins Twenty = new() { Top = 20, Right = 20, Bottom = 20, Left = 20 };

    /// <summary>A paragraph of numbered words, <c>w1</c> to <c>wN</c>, several lines long.</summary>
    private static TextNode Words(int count, NodeStyle? style = null)
        => new() { Content = string.Join(" ", Enumerable.Range(1, count).Select(i => "w" + i.ToString(CultureInfo.InvariantCulture))), Style = style };

    private static DocumentModel Document(params DocumentNode[] content)
        => new DocumentBuilder().WithMargins(Twenty).Page(new DocumentPage { Content = content }).Build();

    /// <summary>The distinct baselines on a page of the words that start with <paramref name="prefix" />: how many of its lines the page holds.</summary>
    private static int LinesOn(byte[] pdf, int page, string prefix)
    {
        using var document = PdfDocument.Open(pdf);
        if (page > document.NumberOfPages)
            return 0;
        return document.GetPage(page).GetWords().Where(w => w.Text.StartsWith(prefix, StringComparison.Ordinal))
            .Select(w => Math.Round(w.BoundingBox.Bottom, 1)).Distinct().Count();
    }

    /// <summary>The spacer, in mm, that leaves exactly <paramref name="lines" /> lines of the block on the first page when it is laid out without the rule.</summary>
    private static double SpacerLeaving(int lines, Func<double, DocumentModel> build, string prefix)
    {
        for (var mm = 150.0; mm < 257; mm += 0.25)
        {
            if (LinesOn(ManagedPdfRenderer.Render(build(mm), Fixed), 1, prefix) == lines)
                return mm;
        }

        throw new InvalidOperationException($"No spacer leaves {lines} lines of the block on the first page.");
    }

    [Fact]
    public void Keep_together_moves_a_paragraph_that_would_split_whole_to_the_next_page()
    {
        DocumentModel Build(double mm, NodeStyle? style) => Document(new SpacerNode { Height = mm }, Words(120, style));
        var spacer = SpacerLeaving(3, mm => Build(mm, null), "w");

        var kept = ManagedPdfRenderer.Render(Build(spacer, new NodeStyle { KeepTogether = true }), Fixed);

        Assert.Equal(0, LinesOn(kept, 1, "w"));
        Assert.Equal(LinesOn(ManagedPdfRenderer.Render(Build(spacer, null), Fixed), 1, "w") + LinesOn(ManagedPdfRenderer.Render(Build(spacer, null), Fixed), 2, "w"), LinesOn(kept, 2, "w"));
    }

    [Fact]
    public void Keep_together_moves_a_table_that_would_split_whole_to_the_next_page()
    {
        DocumentModel Build(double mm, bool keep) => Document(
            new SpacerNode { Height = mm },
            new TableNode
            {
                Style = keep ? new NodeStyle { KeepTogether = true } : null,
                Columns = [new TableColumn(), new TableColumn()],
                Rows = [.. Enumerable.Range(1, 8).Select(i => new TableRow { Cells = [new TableCell { Content = [new TextNode { Content = $"r{i}" }] }, new TableCell { Content = [new TextNode { Content = "x" }] }] })],
            });
        var spacer = SpacerLeaving(3, mm => Build(mm, false), "r");

        var kept = ManagedPdfRenderer.Render(Build(spacer, true), Fixed);

        Assert.Equal(0, LinesOn(kept, 1, "r"));
        Assert.Equal(8, LinesOn(kept, 2, "r"));
    }

    [Fact]
    public void Keep_together_moves_a_list_and_a_container_whole_to_the_next_page()
    {
        ListNode List(NodeStyle? style) => new() { Style = style, Items = [.. Enumerable.Range(1, 6).Select(i => new ListItem { Content = [new TextNode { Content = $"i{i}" }] })] };
        ContainerNode Container(NodeStyle? style) => new() { Style = style, Children = [.. Enumerable.Range(1, 6).Select(i => (DocumentNode)new TextNode { Content = $"c{i}" })] };

        var listSpacer = SpacerLeaving(2, mm => Document(new SpacerNode { Height = mm }, List(null)), "i");
        var containerSpacer = SpacerLeaving(2, mm => Document(new SpacerNode { Height = mm }, Container(null)), "c");
        var list = ManagedPdfRenderer.Render(Document(new SpacerNode { Height = listSpacer }, List(new NodeStyle { KeepTogether = true })), Fixed);
        var container = ManagedPdfRenderer.Render(Document(new SpacerNode { Height = containerSpacer }, Container(new NodeStyle { KeepTogether = true })), Fixed);

        Assert.Equal(0, LinesOn(list, 1, "i"));
        Assert.Equal(6, LinesOn(list, 2, "i"));
        Assert.Equal(0, LinesOn(container, 1, "c"));
        Assert.Equal(6, LinesOn(container, 2, "c"));
    }

    [Fact]
    public void A_block_kept_together_that_is_taller_than_a_page_still_splits_starting_where_it_is()
    {
        var pdf = ManagedPdfRenderer.Render(Document(new TextNode { Content = "Intro" }, Words(1500, new NodeStyle { KeepTogether = true })), Fixed);

        Assert.True(LinesOn(pdf, 1, "w") > 10, "the block starts on the page it reached");
        Assert.True(LinesOn(pdf, 2, "w") > 10, "and continues on the next");
    }

    [Fact]
    public void Keep_with_next_carries_a_paragraph_to_the_page_the_next_block_starts_on()
    {
        // The caption fits at the foot of the page; the paragraph after it does not start there.
        DocumentModel Build(double mm, bool keep) => Document(
            new SpacerNode { Height = mm },
            new TextNode { Content = "caption", Style = keep ? new NodeStyle { KeepWithNext = true } : null },
            Words(60));
        var spacer = SpacerLeaving(0, mm => Build(mm, false), "w");
        Assert.Equal(1, LinesOn(ManagedPdfRenderer.Render(Build(spacer, false), Fixed), 1, "caption"));

        var kept = ManagedPdfRenderer.Render(Build(spacer, true), Fixed);

        Assert.Equal(0, LinesOn(kept, 1, "caption"));
        Assert.Equal(1, LinesOn(kept, 2, "caption"));
    }

    [Fact]
    public void Page_break_before_starts_the_block_on_a_new_page_unless_it_is_already_at_the_top_of_one()
    {
        var pdf = ManagedPdfRenderer.Render(Document(
            new TextNode { Content = "first", Style = new NodeStyle { PageBreakBefore = true } },
            new TextNode { Content = "second", Style = new NodeStyle { PageBreakBefore = true } }), Fixed);

        using var document = PdfDocument.Open(pdf);
        Assert.Equal(2, document.NumberOfPages);
        Assert.Equal("first", string.Join(" ", document.GetPage(1).GetWords().Select(w => w.Text)));
        Assert.Equal("second", string.Join(" ", document.GetPage(2).GetWords().Select(w => w.Text)));
    }

    [Fact]
    public void Orphans_move_the_start_of_a_paragraph_that_would_leave_too_few_lines_at_the_foot()
    {
        DocumentModel Build(double mm, NodeStyle? style) => Document(new SpacerNode { Height = mm }, Words(120, style));
        var spacer = SpacerLeaving(1, mm => Build(mm, null), "w");

        var pdf = ManagedPdfRenderer.Render(Build(spacer, new NodeStyle { Orphans = 2 }), Fixed);

        Assert.Equal(0, LinesOn(pdf, 1, "w"));
    }

    [Fact]
    public void Widows_carry_enough_lines_to_the_next_page_that_none_is_left_alone()
    {
        DocumentModel Build(double mm, NodeStyle? style) => Document(new SpacerNode { Height = mm }, Words(120, style));
        var total = LinesOn(ManagedPdfRenderer.Render(Build(0, null), Fixed), 1, "w");
        var spacer = SpacerLeaving(total - 1, mm => Build(mm, null), "w");

        var pdf = ManagedPdfRenderer.Render(Build(spacer, new NodeStyle { Widows = 3 }), Fixed);

        Assert.Equal(total - 3, LinesOn(pdf, 1, "w"));
        Assert.Equal(3, LinesOn(pdf, 2, "w"));
    }

    [Fact]
    public void Orphans_and_widows_never_leave_a_heading_alone_at_the_foot_of_a_page()
    {
        DocumentModel Build(double mm, NodeStyle? style) => Document(new SpacerNode { Height = mm }, new HeadingNode { Content = "Title", Level = 2 }, Words(30, style));
        var spacer = SpacerLeaving(1, mm => Build(mm, null), "w");

        var pdf = ManagedPdfRenderer.Render(Build(spacer, new NodeStyle { Orphans = 2, Widows = 2 }), Fixed);

        Assert.Equal(0, LinesOn(pdf, 1, "Title"));
        Assert.Equal(1, LinesOn(pdf, 2, "Title"));
    }
}
