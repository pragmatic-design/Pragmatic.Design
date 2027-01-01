using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Tokens;

namespace Pragmatic.Documents.Pdf.Tests.Layout;

/// <summary>
///     The section fields, the title and author fields, and page labels, read back through an independent reader: what each
///     page shows, and the <c>/PageLabels</c> number tree a viewer reads its labels from.
/// </summary>
public class SectionFieldsAndPageLabelsTests
{
    private static readonly ManagedPdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero) };

    private static DocumentNode[] Footer(params DocumentNode[] nodes) => nodes;

    private static string Words(PdfDocument document, int page) => string.Join(" ", document.GetPage(page).GetWords().Select(w => w.Text));

    private static string FooterWords(PdfDocument document, int page)
        => string.Join(" ", document.GetPage(page).GetWords().Where(w => w.BoundingBox.Bottom < 60).Select(w => w.Text));

    private static DocumentModel ThreeSections(Func<int, PageLabel?> label)
    {
        var footer = Footer(
            new TextNode { Content = "Page " }, new FieldNode { FieldType = FieldType.Page },
            new TextNode { Content = " sec " }, new FieldNode { FieldType = FieldType.SectionPage },
            new TextNode { Content = " of " }, new FieldNode { FieldType = FieldType.SectionPages });
        var builder = new DocumentBuilder().Title("Annual report").Author("Ann Lee");
        int[] pages = [2, 3, 1];
        for (var s = 0; s < pages.Length; s++)
        {
            var section = s;
            builder.Page(new DocumentPage
            {
                Footer = footer,
                PageLabel = label(section),
                Content = [.. Enumerable.Range(0, pages[section]).SelectMany(i => i == 0
                    ? new DocumentNode[] { new TextNode { Content = $"Section {section + 1}" } }
                    : [new PageBreakNode(), new TextNode { Content = $"Section {section + 1} continued" }])],
            });
        }

        return builder.Build();
    }

    [Fact]
    public void A_footer_shows_the_page_s_number_in_its_section_and_the_section_s_page_count()
    {
        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(ThreeSections(_ => null), Fixed));

        Assert.Equal(6, document.NumberOfPages);
        string[] expected = ["Page 1 sec 1 of 2", "Page 2 sec 2 of 2", "Page 3 sec 1 of 3", "Page 4 sec 2 of 3", "Page 5 sec 3 of 3", "Page 6 sec 1 of 1"];
        for (var p = 1; p <= 6; p++)
            Assert.Equal(expected[p - 1], FooterWords(document, p));
    }

    [Fact]
    public void The_last_page_of_a_section_carries_that_section_s_footer_not_the_next_one_s()
    {
        var model = new DocumentBuilder()
            .Page(p => p.Footer(new TextNode { Content = "Alpha" }).Text("One").PageBreak().Text("Two"))
            .Page(p => p.Footer(new TextNode { Content = "Beta" }).Text("Three"))
            .Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));

        Assert.Equal("Alpha", FooterWords(document, 1));
        Assert.Equal("Alpha", FooterWords(document, 2));
        Assert.Equal("Beta", FooterWords(document, 3));
    }

    [Fact]
    public void In_the_body_the_section_fields_are_resolved_where_the_line_lands()
    {
        var model = new DocumentBuilder()
            .Page(p => p.Text("First section"))
            .Page(p => p
                .Text("Second section")
                .PageBreak()
                .Paragraph(new TextNode { Content = "Here " }, new FieldNode { FieldType = FieldType.SectionPage },
                    new TextNode { Content = " / " }, new FieldNode { FieldType = FieldType.SectionPages })
                .PageBreak()
                .Text("Last"))
            .Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));

        Assert.Equal("Here 2 / 3", Words(document, 3));
    }

    [Fact]
    public void The_title_and_author_fields_print_the_document_s_title_and_author()
    {
        var model = new DocumentBuilder().Title("Annual report").Author("Ann Lee")
            .Page(p => p
                .Paragraph(new FieldNode { FieldType = FieldType.Title }, new TextNode { Content = " by " }, new FieldNode { FieldType = FieldType.Author })
                .Footer(new FieldNode { FieldType = FieldType.Title }))
            .Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));

        Assert.Contains("Annual report by Ann Lee", Words(document, 1), StringComparison.Ordinal);
        Assert.Equal("Annual report", FooterWords(document, 1));
    }

    [Fact]
    public void The_page_field_shows_the_label_and_a_section_without_one_continues_the_one_before()
    {
        var model = ThreeSections(s => s switch
        {
            0 => new PageLabel { Style = PageLabelStyle.LowerRoman },
            1 => new PageLabel { Prefix = "A-", Start = 1 },
            _ => null,
        });

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));

        string[] expected = ["i", "ii", "A-1", "A-2", "A-3", "A-4"];
        for (var p = 1; p <= 6; p++)
            Assert.StartsWith("Page " + expected[p - 1] + " sec", FooterWords(document, p), StringComparison.Ordinal);
    }

    [Fact]
    public void In_the_body_the_page_field_shows_the_label_of_the_page_the_line_lands_on()
    {
        var model = new DocumentBuilder()
            .Page(p => p.Label(PageLabelStyle.UpperRoman)
                .Text("Preface")
                .PageBreak()
                .Paragraph(new TextNode { Content = "On page " }, new FieldNode { FieldType = FieldType.Page }))
            .Build();

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));

        Assert.Equal("On page II", Words(document, 2));
    }

    [Fact]
    public void The_catalog_numbers_the_label_ranges_from_the_first_page_of_each_labelled_section()
    {
        var model = ThreeSections(s => s switch
        {
            1 => new PageLabel { Style = PageLabelStyle.UpperAlpha, Prefix = "Annex ", Start = 3 },
            2 => new PageLabel { Style = PageLabelStyle.LowerRoman },
            _ => null,
        });

        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(model, Fixed));
        var labels = Assert.IsType<DictionaryToken>(Resolve(document, document.Structure.Catalog.CatalogDictionary.Data["PageLabels"]));
        var nums = Assert.IsType<ArrayToken>(Resolve(document, labels.Data["Nums"])).Data;

        // The first section sets none: its pages are numbered from 1 in decimal, as a range starting at the first page.
        Assert.Equal(6, nums.Count);
        Assert.Equal(0, Assert.IsType<NumericToken>(nums[0]).Int);
        var first = Assert.IsType<DictionaryToken>(Resolve(document, nums[1]));
        Assert.Equal("D", Assert.IsType<NameToken>(first.Data["S"]).Data);

        Assert.Equal(2, Assert.IsType<NumericToken>(nums[2]).Int);
        var annex = Assert.IsType<DictionaryToken>(Resolve(document, nums[3]));
        Assert.Equal("A", Assert.IsType<NameToken>(annex.Data["S"]).Data);
        Assert.Equal("Annex ", Assert.IsAssignableFrom<IDataToken<string>>(annex.Data["P"]).Data);
        Assert.Equal(3, Assert.IsType<NumericToken>(annex.Data["St"]).Int);

        Assert.Equal(5, Assert.IsType<NumericToken>(nums[4]).Int);
        var last = Assert.IsType<DictionaryToken>(Resolve(document, nums[5]));
        Assert.Equal("r", Assert.IsType<NameToken>(last.Data["S"]).Data);
        Assert.False(last.Data.ContainsKey("St"), "a range starting at 1 leaves /St out");
    }

    [Fact]
    public void A_document_whose_sections_set_no_label_has_no_label_tree()
    {
        using var document = PdfDocument.Open(ManagedPdfRenderer.Render(ThreeSections(_ => null), Fixed));

        Assert.False(document.Structure.Catalog.CatalogDictionary.Data.ContainsKey("PageLabels"));
    }

    private static IToken Resolve(PdfDocument document, IToken token)
        => token is IndirectReferenceToken reference ? document.Structure.GetObject(reference.Data).Data : token;
}
