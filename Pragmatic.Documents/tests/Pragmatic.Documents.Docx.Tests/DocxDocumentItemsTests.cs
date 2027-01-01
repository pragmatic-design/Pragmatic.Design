using System.Xml.Linq;
using Pragmatic.Documents.Model;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Documents.Docx.Tests;

/// <summary>
///     Pagination, page labels, section fields, watermarks and attachments in DOCX: rendered as the WordprocessingML that says
///     the same thing, or refused with a <see cref="DocxRenderException" /> that names what cannot be said, never dropped.
/// </summary>
public class DocxDocumentItemsTests
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private static XDocument Body(DocumentModel model, DocxRenderOptions? options = null)
        => DocxTestHelper.GetPart(DocxRenderer.Render(model, options: options), "word/document.xml");

    private static DocumentModel Sections(params DocumentPage[] pages) => new() { Pages = pages };

    private static DocumentPage Section(PageLabel? label = null, params DocumentNode[] content) => new() { PageLabel = label, Content = content };

    /// <summary>The instructions of the fields in a part, trimmed, in order.</summary>
    private static List<string> Instructions(XContainer part) => [.. part.Descendants(W + "instrText").Select(e => e.Value.Trim())];

    [Fact]
    public void A_paragraph_s_pagination_becomes_its_paragraph_properties_in_schema_order()
    {
        var style = new NodeStyle { KeepTogether = true, KeepWithNext = true, PageBreakBefore = true, Orphans = 2, Widows = 2, TextAlign = TextAlign.Center };

        var properties = Body(Sections(Section(null, new TextNode { Content = "x", Style = style }))).Descendants(W + "pPr").First();

        properties.Elements().Select(e => e.Name.LocalName).Should().Equal("keepNext", "keepLines", "pageBreakBefore", "widowControl", "jc");
        properties.Element(W + "widowControl")!.Attribute(W + "val").Should().BeNull();
    }

    [Fact]
    public void Orphans_and_widows_of_one_line_turn_widow_control_off()
    {
        var properties = Body(Sections(Section(null, new TextNode { Content = "x", Style = new NodeStyle { Orphans = 1, Widows = 1 } }))).Descendants(W + "pPr").First();

        properties.Element(W + "widowControl")!.Attribute(W + "val")!.Value.Should().Be("0");
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(2, 1)]
    [InlineData(2, null)]
    public void Orphans_and_widows_word_cannot_express_are_refused(int? orphans, int? widows)
    {
        var model = Sections(Section(null, new TextNode { Content = "x", Style = new NodeStyle { Orphans = orphans, Widows = widows } }));

        var error = Assert.Throws<DocxRenderException>(() => DocxRenderer.Render(model));

        error.Message.Should().Contain("widow control");
    }

    [Fact]
    public void Pagination_on_a_block_that_is_not_a_paragraph_is_refused_naming_the_block_and_the_rule()
    {
        var table = new TableNode
        {
            Style = new NodeStyle { KeepTogether = true },
            Columns = [new TableColumn()],
            Rows = [new TableRow { Cells = [new TableCell { Content = [new TextNode { Content = "a" }] }] }],
        };

        var error = Assert.Throws<DocxRenderException>(() => DocxRenderer.Render(Sections(Section(null, table))));

        error.Message.Should().Contain("TableNode");
        error.Message.Should().Contain("KeepTogether");
    }

    [Fact]
    public void A_field_as_a_block_keeps_its_pagination()
    {
        var properties = Body(Sections(Section(null, new FieldNode { FieldType = FieldType.Title, Style = new NodeStyle { KeepWithNext = true } })))
            .Descendants(W + "pPr").First();

        properties.Element(W + "keepNext").Should().NotBeNull();
    }

    [Fact]
    public void Page_labels_become_each_section_s_page_number_format_and_restart()
    {
        var body = Body(Sections(
            Section(new PageLabel { Style = PageLabelStyle.LowerRoman }, new TextNode { Content = "front" }),
            Section(null, new TextNode { Content = "continues" }),
            Section(new PageLabel { Style = PageLabelStyle.UpperAlpha, Start = 3 }, new TextNode { Content = "annex" })));

        var numbering = body.Descendants(W + "sectPr").Select(s => s.Element(W + "pgNumType")).ToList();

        numbering.Should().HaveCount(3);
        numbering[0]!.Attribute(W + "fmt")!.Value.Should().Be("lowerRoman");
        numbering[0]!.Attribute(W + "start")!.Value.Should().Be("1");
        numbering[1]!.Attribute(W + "fmt")!.Value.Should().Be("lowerRoman");
        numbering[1]!.Attribute(W + "start").Should().BeNull();
        numbering[2]!.Attribute(W + "fmt")!.Value.Should().Be("upperLetter");
        numbering[2]!.Attribute(W + "start")!.Value.Should().Be("3");
    }

    [Fact]
    public void Without_page_labels_no_section_sets_a_page_number_format()
    {
        var body = Body(Sections(Section(null, new TextNode { Content = "a" }), Section(null, new TextNode { Content = "b" })));

        body.Descendants(W + "pgNumType").Should().BeEmpty();
    }

    [Fact]
    public void A_page_field_in_a_section_whose_label_has_a_prefix_shows_the_prefix_before_the_number()
    {
        var model = Sections(Section(new PageLabel { Style = PageLabelStyle.Decimal, Prefix = "Annex " },
            new ParagraphNode { Children = [new FieldNode { FieldType = FieldType.Page }] }));

        var paragraph = Body(model).Descendants(W + "p").First();

        paragraph.Descendants(W + "t").First().Value.Should().Be("Annex ");
        Instructions(paragraph).Should().Equal("PAGE");
    }

    [Fact]
    public void A_page_field_in_a_section_labelled_with_no_number_shows_only_the_prefix()
    {
        var model = Sections(Section(new PageLabel { Style = PageLabelStyle.None, Prefix = "Cover" },
            new ParagraphNode { Children = [new FieldNode { FieldType = FieldType.Page }] }));

        var paragraph = Body(model).Descendants(W + "p").First();

        Instructions(paragraph).Should().BeEmpty();
        paragraph.Descendants(W + "t").Single().Value.Should().Be("Cover");
    }

    [Fact]
    public void Section_title_and_author_fields_become_word_s_fields()
    {
        var model = new DocumentModel
        {
            Title = "Report",
            Author = "Ada",
            Pages = [Section(new PageLabel { Start = 3 },
                new ParagraphNode
                {
                    Children =
                    [
                        new FieldNode { FieldType = FieldType.SectionPage }, new FieldNode { FieldType = FieldType.SectionPages },
                        new FieldNode { FieldType = FieldType.Title }, new FieldNode { FieldType = FieldType.Author },
                    ],
                })],
        };

        var paragraph = Body(model).Descendants(W + "p").First();

        Instructions(paragraph).Should().Equal("=", "PAGE \\* Arabic", "- 2", "SECTIONPAGES", "TITLE", "AUTHOR");
        paragraph.Descendants(W + "t").Select(t => t.Value).Should().Contain("Report");
        paragraph.Descendants(W + "t").Select(t => t.Value).Should().Contain("Ada");
    }

    [Fact]
    public void The_section_page_of_the_first_section_is_the_page_number()
    {
        var model = Sections(Section(null, new ParagraphNode { Children = [new FieldNode { FieldType = FieldType.SectionPage }] }));

        Instructions(Body(model)).Should().Equal("PAGE \\* Arabic");
    }

    [Fact]
    public void A_section_page_in_a_section_that_does_not_restart_its_numbering_is_refused()
    {
        var model = Sections(
            Section(null, new TextNode { Content = "one" }),
            Section(null, new ParagraphNode { Children = [new FieldNode { FieldType = FieldType.SectionPage }] }));

        var error = Assert.Throws<DocxRenderException>(() => DocxRenderer.Render(model));

        error.Message.Should().Contain("SectionPage");
        error.Message.Should().Contain("section 2");
    }

    [Fact]
    public void A_section_page_in_a_footer_is_resolved_against_the_footer_s_section()
    {
        var model = Sections(
            Section(null, new TextNode { Content = "one" }),
            new DocumentPage { PageLabel = new PageLabel { Start = 5 }, Footer = [new FieldNode { FieldType = FieldType.SectionPage }], Content = [new TextNode { Content = "two" }] });

        var footer = DocxTestHelper.GetPart(DocxRenderer.Render(model), "word/footer2.xml");

        Instructions(footer).Should().Equal("=", "PAGE \\* Arabic", "- 4");
    }

    [Fact]
    public void A_watermark_is_refused_unless_the_options_ignore_it()
    {
        var onDocument = new DocumentModel { Watermark = new Watermark { Text = "DRAFT" }, Pages = [Section(null, new TextNode { Content = "x" })] };
        var onSection = Sections(new DocumentPage { Watermark = new Watermark { Text = "DRAFT" }, Content = [new TextNode { Content = "x" }] });

        Assert.Throws<DocxRenderException>(() => DocxRenderer.Render(onDocument)).Message.Should().Contain("IgnoreWatermarks");
        Assert.Throws<DocxRenderException>(() => DocxRenderer.Render(onSection)).Message.Should().Contain("section 1");
        DocxRenderer.Render(onDocument, options: new DocxRenderOptions { IgnoreWatermarks = true }).Should().NotBeEmpty();
    }

    [Fact]
    public void An_attachment_is_refused_unless_the_options_ignore_it()
    {
        var model = new DocumentModel
        {
            Attachments = [new DocumentAttachment { FileName = "data.xml", Content = [1, 2, 3], MimeType = "text/xml" }],
            Pages = [Section(null, new TextNode { Content = "x" })],
        };

        var error = Assert.Throws<DocxRenderException>(() => DocxRenderer.Render(model));

        error.Message.Should().Contain("data.xml");
        error.Message.Should().Contain("IgnoreAttachments");
        var docx = DocxRenderer.Render(model, options: new DocxRenderOptions { IgnoreAttachments = true });
        DocxTestHelper.GetEntryNames(docx).Should().NotContain(name => name.Contains("data.xml"));
    }
}
