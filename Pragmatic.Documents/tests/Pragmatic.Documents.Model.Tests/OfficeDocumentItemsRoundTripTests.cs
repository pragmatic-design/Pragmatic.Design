using Pragmatic.Testing.Assertions;

namespace Pragmatic.Documents.Model.Tests;

/// <summary>Pagination, watermarks, page labels, the new fields and attachments keep every value through the JSON form.</summary>
public class OfficeDocumentItemsRoundTripTests
{
    private static DocumentModel RoundTrip(DocumentModel model) => DocumentSerializer.Deserialize(DocumentSerializer.Serialize(model))!;

    [Fact]
    public void Pagination_properties_survive_the_json_form()
    {
        var style = new NodeStyle { KeepTogether = true, KeepWithNext = true, PageBreakBefore = true, Orphans = 3, Widows = 2 };
        var model = new DocumentBuilder().Page(p => p.Text("Kept", style)).Build();

        var read = RoundTrip(model).Pages[0].Content[0].Style!;

        read.KeepTogether.Should().Be(true);
        read.KeepWithNext.Should().Be(true);
        read.PageBreakBefore.Should().Be(true);
        read.Orphans.Should().Be(3);
        read.Widows.Should().Be(2);
    }

    [Fact]
    public void Watermarks_of_the_document_and_of_a_section_survive_the_json_form()
    {
        var text = new Watermark
        {
            Text = "DRAFT", Opacity = 0.3, Rotation = 30, Anchor = WatermarkAnchor.TopRight, Size = 48, Color = "#ff0000",
            Layer = WatermarkLayer.OverContent,
        };
        var image = new Watermark { Image = "resource:logo", Size = 40, Rotation = 0 };
        var model = new DocumentBuilder().Watermark(text).Page(p => p.Watermark(image).Text("Body")).Build();

        var read = RoundTrip(model);

        read.Watermark.Should().Be(text);
        read.Pages[0].Watermark.Should().Be(image);
    }

    [Fact]
    public void A_page_label_survives_the_json_form()
    {
        var model = new DocumentBuilder().Page(p => p.Label(PageLabelStyle.UpperAlpha, "Annex ", 3).Text("Body")).Build();

        RoundTrip(model).Pages[0].PageLabel.Should().Be(new PageLabel { Style = PageLabelStyle.UpperAlpha, Prefix = "Annex ", Start = 3 });
    }

    [Fact]
    public void The_new_fields_survive_the_json_form()
    {
        var model = new DocumentBuilder().Page(p => p
            .Field(FieldType.SectionPage)
            .Field(FieldType.SectionPages)
            .Field(FieldType.Title)
            .Field(FieldType.Author)).Build();

        var fields = RoundTrip(model).Pages[0].Content.Select(n => n.Should().BeOfType<FieldNode>().Subject.FieldType).ToList();

        fields.Should().Equal(FieldType.SectionPage, FieldType.SectionPages, FieldType.Title, FieldType.Author);
    }

    [Fact]
    public void An_attachment_survives_the_json_form_with_its_bytes()
    {
        var attachment = new DocumentAttachment
        {
            FileName = "factur-x.xml",
            Content = "<Invoice/>"u8.ToArray(),
            MimeType = "application/xml",
            Description = "The invoice's data",
            Relationship = AttachmentRelationship.Data,
            Modified = new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero),
        };
        var model = new DocumentBuilder().Attach(attachment).Page(p => p.Text("Body")).Build();

        var read = RoundTrip(model).Attachments!.Should().ContainSingle().Subject;

        read.FileName.Should().Be("factur-x.xml");
        read.Content.Should().Equal("<Invoice/>"u8.ToArray());
        read.MimeType.Should().Be("application/xml");
        read.Description.Should().Be("The invoice's data");
        read.Relationship.Should().Be(AttachmentRelationship.Data);
        read.Modified.Should().Be(attachment.Modified);
    }

    [Theory]
    [InlineData(PageLabelStyle.Decimal, 1, 0, "1")]
    [InlineData(PageLabelStyle.Decimal, 5, 2, "7")]
    [InlineData(PageLabelStyle.LowerRoman, 1, 3, "iv")]
    [InlineData(PageLabelStyle.UpperRoman, 1, 1993, "MCMXCIV")]
    [InlineData(PageLabelStyle.UpperRoman, 4000, 0, "MMMM")]
    [InlineData(PageLabelStyle.LowerAlpha, 1, 0, "a")]
    [InlineData(PageLabelStyle.LowerAlpha, 1, 25, "z")]
    [InlineData(PageLabelStyle.UpperAlpha, 1, 26, "AA")]
    [InlineData(PageLabelStyle.UpperAlpha, 1, 53, "BBB")]
    [InlineData(PageLabelStyle.None, 1, 4, "")]
    public void A_page_label_writes_the_number_in_its_style(PageLabelStyle style, int start, int index, string expected)
    {
        new PageLabel { Style = style, Start = start }.Format(index).Should().Be(expected);
    }

    [Fact]
    public void A_page_label_puts_its_prefix_before_the_number()
    {
        new PageLabel { Prefix = "A-", Start = 1 }.Format(0).Should().Be("A-1");
    }
}
