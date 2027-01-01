using System.Text.Json;
using Pragmatic.Documents.Model;
using Pragmatic.Documents.Templating.Data;
using Pragmatic.Documents.Templating.Expressions;
using Pragmatic.Documents.Templates.Nodes;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Documents.Templates.Tests;

/// <summary>
///     What the resolver does with a template's style, fields and attachments when the template is built in code or read from
///     JSON, where no markup parser stands in front of it.
/// </summary>
public class DocumentItemsResolutionTests
{
    private readonly DocumentTemplateResolver _resolver = new();

    private static DocumentTemplate Content(params DocumentNodeTemplate[] nodes) => new() { Pages = [new DocumentPageTemplate { Content = nodes }] };

    [Fact]
    public async Task A_template_s_style_is_the_style_of_every_node_its_directive_makes()
    {
        var template = Content(new TextTemplate
        {
            Content = "{{line}}",
            Directives = new() { For = "line in lines" },
            Style = new NodeStyle { KeepWithNext = true },
        });

        var model = await _resolver.ResolveAsync(template, new TemplateDataContext().AddSource("lines", new[] { "a", "b" }));

        model.Pages[0].Content.Should().HaveCount(2);
        model.Pages[0].Content.Should().AllSatisfy(node => node.Style!.KeepWithNext.Should().Be(true));
    }

    [Fact]
    public async Task A_style_on_a_template_that_has_no_node_of_its_own_is_refused()
    {
        var template = Content(new ForEachTemplate
        {
            DataSource = "lines",
            ItemName = "item",
            Children = [new TextTemplate { Content = "{{item}}" }],
            Style = new NodeStyle { KeepTogether = true },
        });

        var error = await Assert.ThrowsAsync<TemplateParseException>(async () =>
            await _resolver.ResolveAsync(template, new TemplateDataContext().AddSource("lines", new[] { "a" })));

        error.Message.Should().Contain("ForEachTemplate");
    }

    [Fact]
    public async Task An_attachment_whose_data_is_neither_bytes_nor_text_is_refused()
    {
        var template = Content() with { Attachments = [new AttachmentTemplate { FileName = "a.bin", Source = "amount" }] };

        var error = await Assert.ThrowsAsync<TemplateParseException>(async () =>
            await _resolver.ResolveAsync(template, new TemplateDataContext().AddSource("amount", 12.5m)));

        error.Message.Should().Contain("Decimal");
    }

    [Fact]
    public async Task An_attachment_whose_data_has_no_value_is_refused()
    {
        var template = Content() with { Attachments = [new AttachmentTemplate { FileName = "a.bin", Source = "missing" }] };

        var error = await Assert.ThrowsAsync<TemplateParseException>(async () => await _resolver.ResolveAsync(template, new TemplateDataContext()));

        error.Message.Should().Contain("no value");
    }

    [Fact]
    public async Task An_attachment_with_both_or_neither_source_of_content_is_refused()
    {
        var both = Content() with { Attachments = [new AttachmentTemplate { FileName = "a.txt", Source = "x", Content = "y" }] };
        var neither = Content() with { Attachments = [new AttachmentTemplate { FileName = "a.txt" }] };

        (await Assert.ThrowsAsync<TemplateParseException>(async () => await _resolver.ResolveAsync(both, new TemplateDataContext())))
            .Message.Should().Contain("exactly one");
        (await Assert.ThrowsAsync<TemplateParseException>(async () => await _resolver.ResolveAsync(neither, new TemplateDataContext())))
            .Message.Should().Contain("exactly one");
    }

    [Fact]
    public void A_template_with_the_new_items_survives_a_json_round_trip()
    {
        var template = Content(
                new FieldTemplate { Type = FieldType.SectionPages, Style = new NodeStyle { KeepTogether = true } },
                new TextTemplate { Content = "x", Style = new NodeStyle { Orphans = 2, Widows = 3 } })
            with
            {
                Watermark = new Watermark { Text = "{{state}}", Layer = WatermarkLayer.OverContent },
                Attachments = [new AttachmentTemplate { FileName = "a.xml", Source = "xml", Relationship = AttachmentRelationship.Source }],
            };

        var json = JsonSerializer.Serialize(template);
        var back = JsonSerializer.Deserialize<DocumentTemplate>(json)!;

        back.Pages[0].Content[0].Should().Be(template.Pages[0].Content[0]);
        back.Pages[0].Content[1].Should().Be(template.Pages[0].Content[1]);
        back.Watermark.Should().Be(template.Watermark);
        back.Attachments.Should().HaveCount(1);
        back.Attachments[0].Should().Be(template.Attachments[0]);
    }
}
