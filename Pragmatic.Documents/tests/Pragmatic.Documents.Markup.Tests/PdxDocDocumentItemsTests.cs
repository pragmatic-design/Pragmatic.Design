using Pragmatic.Documents.Model;
using Pragmatic.Documents.Templating.Data;
using Pragmatic.Documents.Templates;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Documents.Markup.Tests;

/// <summary>
///     The markup for pagination, fields, watermarks, page labels and attachments, read from text and resolved into the model
///     the renderers take; a value that is not one is refused with its name, not read as the default.
/// </summary>
public class PdxDocDocumentItemsTests
{
    private static async Task<DocumentModel> Resolve(string markup, TemplateDataContext? data = null)
        => await new DocumentTemplateResolver().ResolveAsync(PdxDocParser.Parse(markup), data ?? new TemplateDataContext());

    [Fact]
    public async Task Pagination_attributes_become_the_style_of_the_block()
    {
        var model = await Resolve("""
            <document>
                <heading level="2" keep-with-next="true">Totals</heading>
                <table keep-together="true"><column>A</column><row><cell>1</cell></row></table>
                <paragraph page-break-before="true" orphans="2" widows="3"><text>Body</text></paragraph>
                <text>Plain</text>
            </document>
            """);

        var content = model.Pages[0].Content;
        content[0].Style!.KeepWithNext.Should().Be(true);
        content[1].Style!.KeepTogether.Should().Be(true);
        content[2].Style!.PageBreakBefore.Should().Be(true);
        content[2].Style!.Orphans.Should().Be(2);
        content[2].Style!.Widows.Should().Be(3);
        content[3].Style.Should().BeNull();
    }

    [Theory]
    [InlineData("""<text keep-together="yes">x</text>""", "is not true or false")]
    [InlineData("""<text orphans="0">x</text>""", "orphans=\"0\"> is not a whole number of at least 1")]
    [InlineData("""<text widows="two">x</text>""", "widows=\"two\"> is not a whole number")]
    [InlineData("""<spacer keep-together="true"/>""", "Unknown attribute 'keep-together'")]
    [InlineData("""<for-each source="items" keep-with-next="true"><text>x</text></for-each>""", "Unknown attribute 'keep-with-next'")]
    public void A_pagination_attribute_that_is_not_one_is_refused(string element, string named)
    {
        var error = Assert.Throws<MarkupParseException>(() => PdxDocParser.Parse($"<document>{element}</document>"));

        error.Message.Should().Contain(named);
    }

    [Fact]
    public async Task A_field_element_resolves_to_the_field_it_names()
    {
        var model = await Resolve("""
            <document>
                <paragraph><text>Page </text><field type="section-page"/><text> of </text><field type="section-pages"/></paragraph>
                <field type="title"/>
                <field type="date" format="{{fmt}}"/>
            </document>
            """, new TemplateDataContext().AddSource("fmt", "yyyy-MM-dd"));

        var paragraph = model.Pages[0].Content[0].Should().BeOfType<ParagraphNode>().Subject;
        paragraph.Children[1].Should().BeOfType<FieldNode>().Which.FieldType.Should().Be(FieldType.SectionPage);
        paragraph.Children[3].Should().BeOfType<FieldNode>().Which.FieldType.Should().Be(FieldType.SectionPages);
        model.Pages[0].Content[1].Should().BeOfType<FieldNode>().Which.FieldType.Should().Be(FieldType.Title);
        model.Pages[0].Content[2].Should().BeOfType<FieldNode>().Which.Format.Should().Be("yyyy-MM-dd");
    }

    [Fact]
    public void A_field_of_no_known_type_is_refused()
    {
        var error = Assert.Throws<MarkupParseException>(() => PdxDocParser.Parse("""<document><field type="chapter"/></document>"""));

        error.Message.Should().Contain("chapter");
    }

    [Fact]
    public async Task Watermarks_on_the_document_and_on_a_page_resolve_with_their_expressions()
    {
        var model = await Resolve("""
            <document>
                <watermark text="{{state}}" opacity="0.3" rotation="30" anchor="top-right" size="40" color="#FF0000" layer="over"/>
                <page><text>One</text></page>
                <page><watermark image="resource:logo" rotation="0"/><text>Two</text></page>
            </document>
            """, new TemplateDataContext().AddSource("state", "DRAFT"));

        model.Watermark.Should().Be(new Watermark
        {
            Text = "DRAFT", Opacity = 0.3, Rotation = 30, Anchor = WatermarkAnchor.TopRight, Size = 40, Color = "#FF0000", Layer = WatermarkLayer.OverContent,
        });
        model.Pages[0].Watermark.Should().BeNull();
        model.Pages[1].Watermark.Should().Be(new Watermark { Image = "resource:logo", Rotation = 0 });
        model.Pages[1].Content.Should().HaveCount(1);
    }

    [Theory]
    [InlineData("""<watermark/>""", "exactly one of 'text' and 'image'")]
    [InlineData("""<watermark text="A" image="resource:b"/>""", "exactly one of 'text' and 'image'")]
    [InlineData("""<watermark text="A" anchor="middle"/>""", "middle")]
    [InlineData("""<watermark text="A" layer="under"/>""", "under")]
    [InlineData("""<watermark text="A" opacity="half"/>""", "opacity=\"half\"> is not a number")]
    [InlineData("""<watermark text="A"/><watermark text="B"/>""", "2 <watermark>")]
    public void A_watermark_that_is_not_one_is_refused(string element, string named)
    {
        var error = Assert.Throws<MarkupParseException>(() => PdxDocParser.Parse($"<document>{element}<text>x</text></document>"));

        error.Message.Should().Contain(named);
    }

    [Fact]
    public async Task A_page_s_label_attributes_become_its_page_label()
    {
        var model = await Resolve("""
            <document>
                <page label-style="lower-roman"><text>Front</text></page>
                <page><text>Continues</text></page>
                <page label-style="upper-alpha" label-prefix="Annex {{n}}-" label-start="3"><text>Annex</text></page>
            </document>
            """, new TemplateDataContext().AddSource("n", 2));

        model.Pages[0].PageLabel.Should().Be(new PageLabel { Style = PageLabelStyle.LowerRoman });
        model.Pages[1].PageLabel.Should().BeNull();
        model.Pages[2].PageLabel.Should().Be(new PageLabel { Style = PageLabelStyle.UpperAlpha, Prefix = "Annex 2-", Start = 3 });
    }

    [Theory]
    [InlineData("""label-style="greek" """, "\"greek\"> is not a label style")]
    [InlineData("""label-start="0" """, "label-start=\"0\"> is not a whole number of at least 1")]
    public void A_page_label_that_is_not_one_is_refused(string attributes, string named)
    {
        var error = Assert.Throws<MarkupParseException>(() => PdxDocParser.Parse($"<document><page {attributes}><text>x</text></page></document>"));

        error.Message.Should().Contain(named);
    }

    [Fact]
    public async Task Attachments_take_their_bytes_from_the_data_or_from_their_text()
    {
        var invoice = new byte[] { 0x3C, 0x61, 0x2F, 0x3E };
        var model = await Resolve("""
            <document>
                <attachment name="invoice-{{number}}.xml" mime="text/xml" source="xml" relationship="data" description="The invoice"/>
                <attachment name="notes.txt" mime="text/plain" content="Paid on {{date}}"/>
                <text>Body</text>
            </document>
            """, new TemplateDataContext().AddSource("number", 7).AddSource("xml", invoice).AddSource("date", "2027-01-01"));

        model.Attachments.Should().HaveCount(2);
        var first = model.Attachments![0];
        first.FileName.Should().Be("invoice-7.xml");
        first.MimeType.Should().Be("text/xml");
        first.Content.Should().Equal(invoice);
        first.Relationship.Should().Be(AttachmentRelationship.Data);
        first.Description.Should().Be("The invoice");
        model.Attachments[1].Content.Should().Equal("Paid on 2027-01-01"u8.ToArray());
        model.Pages[0].Content.Should().HaveCount(1);
    }

    [Theory]
    [InlineData("""<attachment mime="text/plain" content="x"/>""", "'name'")]
    [InlineData("""<attachment name="a.txt"/>""", "exactly one of 'source'")]
    [InlineData("""<attachment name="a.txt" source="x" content="y"/>""", "exactly one of 'source'")]
    [InlineData("""<attachment name="a.txt" content="x" relationship="parent"/>""", "parent")]
    public void An_attachment_that_is_not_one_is_refused(string element, string named)
    {
        var error = Assert.Throws<MarkupParseException>(() => PdxDocParser.Parse($"<document>{element}<text>x</text></document>"));

        error.Message.Should().Contain(named);
    }

    // The examples of docs/markup-parser.md, with content where the page writes an ellipsis.
    [Fact]
    public async Task The_examples_the_markup_guide_gives_resolve_as_it_says()
    {
        var model = await Resolve("""
            <document title="Report">
              <watermark text="DRAFT" opacity="0.1" />
              <attachment name="data.xml" mime="text/xml" source="exportXml" relationship="data" />

              <page label-style="lower-roman"><text>Preface</text></page>
              <page label-style="decimal">
                <heading level="2" page-break-before="true">Annex</heading>
                <table keep-together="true" data-source="items">
                  <row-template><cell>{{item}}</cell></row-template>
                </table>
                <paragraph orphans="2" widows="2"><text>Page </text><field type="page" /></paragraph>
              </page>
              <page label-style="upper-alpha" label-prefix="Annex " label-start="2">
                <watermark image="resource:stamp" size="60" anchor="bottom-right" rotation="0" layer="over" />
                <text>Annex</text>
              </page>
            </document>
            """, new TemplateDataContext().AddSource("exportXml", "<r/>").AddSource("items", new[] { "a", "b" }));

        model.Watermark!.Opacity.Should().Be(0.1);
        model.Attachments![0].Content.Should().Equal("<r/>"u8.ToArray());
        model.Pages[0].PageLabel!.Style.Should().Be(PageLabelStyle.LowerRoman);
        var body = model.Pages[1].Content;
        body[0].Style!.PageBreakBefore.Should().Be(true);
        body[1].Style!.KeepTogether.Should().Be(true);
        body[2].Should().BeOfType<ParagraphNode>().Which.Children[1].Should().BeOfType<FieldNode>().Which.FieldType.Should().Be(FieldType.Page);
        (body[2].Style!.Orphans, body[2].Style!.Widows).Should().Be((2, 2));
        model.Pages[2].PageLabel.Should().Be(new PageLabel { Style = PageLabelStyle.UpperAlpha, Prefix = "Annex ", Start = 2 });
        model.Pages[2].Watermark!.Anchor.Should().Be(WatermarkAnchor.BottomRight);
        model.Pages[2].Watermark!.Layer.Should().Be(WatermarkLayer.OverContent);
    }
}
