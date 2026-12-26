using Pragmatic.Documents.Markup;
using Pragmatic.Documents.Templates;
using Pragmatic.Documents.Templating.Data;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Documents.Pdf.Tests;

/// <summary>
///     Rows made on demand (<see cref="DocumentTemplateResolver.WithLazyRows" />) are read by the renderer as it lays
///     the table out, across page breaks and a repeated header: the PDF is the one the materialised rows give, byte for
///     byte.
/// </summary>
public sealed class LazyRowsRenderTheSamePdfTests
{
    private const string Report = """
        <document title="Shipped lines">
            <page>
                <heading level="2">Shipped lines</heading>
                <table data-source="lines">
                    <header><cell>#</cell><cell>Description</cell><cell>Qty</cell></header>
                    <row-template>
                        <cell>{{item.number}}</cell>
                        <cell>{{item.description}}</cell>
                        <cell>{{item.quantity}}</cell>
                    </row-template>
                </table>
            </page>
        </document>
        """;

    private static readonly PdfRenderOptions Fixed = new() { Now = new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero) };

    [Fact]
    public async Task Render_ATableOverSeveralPages_LazyRowsGiveTheBytesOfMaterialisedRows()
    {
        var template = PdxDocParser.Parse(Report);

        var eager = await new DocumentTemplateResolver().ResolveAsync(template, Data());
        var lazy = await new DocumentTemplateResolver().WithLazyRows().ResolveAsync(template, Data());

        var eagerPdf = PdfRenderer.Render(eager, options: Fixed);
        PdfPageRasterizer.PageCount(eagerPdf).Should().BeGreaterThan(2, "the table must break across pages for the header to repeat");
        PdfRenderer.Render(lazy, options: Fixed).Should().Equal(eagerPdf);
    }

    private static TemplateDataContext Data()
    {
        var lines = Enumerable.Range(1, 150)
            .Select(i => new Dictionary<string, object?>
            {
                ["number"] = i,
                ["description"] = $"Line item {i} of the quarterly shipment",
                ["quantity"] = 1 + i % 12,
            })
            .ToList();
        return new TemplateDataContext().AddSource("lines", lines);
    }
}
