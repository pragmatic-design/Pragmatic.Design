using System.Globalization;
using Pragmatic.Documents.Model;
using Pragmatic.Documents.Templates;
using Pragmatic.Documents.Templates.Nodes;
using Pragmatic.Documents.Templating;
using Pragmatic.Documents.Templating.Data;
using Pragmatic.Documents.Templating.Pipes;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Documents.Templates.Tests;

/// <summary>
///     <see cref="DocumentTemplateResolver.WithLazyRows" />: the rows of a table bound to data are made when the renderer
///     reads them, not when the template is resolved, so a long report does not hold every row of its model at once.
///     What a row reads asynchronously (an async source, a partial from the provider) is fetched before the model is
///     returned, so reading a row never waits.
/// </summary>
public sealed class LazyTableRowsTests
{
    private static readonly List<Dictionary<string, object?>> Items =
    [
        new() { ["name"] = "Widget", ["price"] = 99 },
        new() { ["name"] = "Gadget", ["price"] = 49 },
        new() { ["name"] = "Doohickey", ["price"] = 25 },
    ];

    [Fact]
    public async Task Resolve_WithLazyRows_ARowIsMadeOnlyWhenItIsRead()
    {
        var counter = new CountingPipe();
        var resolver = new DocumentTemplateResolver(PipeRegistry.Default.With(counter)).WithLazyRows();

        var model = await resolver.ResolveAsync(Table(Cell("{{item.name | counted}}")), Data());
        var table = TableOf(model);

        counter.Executions.Should().Be(0, "no row has been read yet");
        table.Rows.Count.Should().Be(3);
        counter.Executions.Should().Be(0, "counting the rows makes none");
        Text(table.Rows[1], 0).Should().Be("Gadget");
        counter.Executions.Should().Be(1);
    }

    [Fact]
    public async Task Resolve_WithoutLazyRows_EveryRowIsMadeAtResolve()
    {
        var counter = new CountingPipe();
        var resolver = new DocumentTemplateResolver(PipeRegistry.Default.With(counter));

        await resolver.ResolveAsync(Table(Cell("{{item.name | counted}}")), Data());

        counter.Executions.Should().Be(3);
    }

    [Fact]
    public async Task Resolve_WithLazyRows_TheRowsAreTheOnesAnEagerResolveMakes()
    {
        var template = Table(
            Cell("{{item.name}}"),
            Cell("{{item.price > 40 ? \"dear\" : \"cheap\"}}"),
            new TableCellTemplate { Content = [new TextTemplate { Content = "on sale", Directives = new TemplateDirectives { If = "item.price < 50" } }] });

        var eager = TableOf(await new DocumentTemplateResolver().ResolveAsync(template, Data()));
        var lazy = TableOf(await new DocumentTemplateResolver().WithLazyRows().ResolveAsync(template, Data()));

        Texts(lazy).Should().Equal(Texts(eager));
        Texts(lazy).Should().Equal("Widget|dear|", "Gadget|dear|on sale", "Doohickey|cheap|on sale");
    }

    [Fact]
    public async Task Resolve_WithLazyRows_AnAsyncSourceARowNamesIsFetchedBeforeTheModelIsReturned()
    {
        var fetches = 0;
        var data = Data().AddSource("company", async ct =>
        {
            await Task.Yield();
            fetches++;
            return new Dictionary<string, object?> { ["name"] = "Pragmatic" };
        });

        var model = await new DocumentTemplateResolver().WithLazyRows()
            .ResolveAsync(Table(Cell("{{company.name}}: {{item.name}}")), data);

        fetches.Should().Be(1);
        Text(TableOf(model).Rows[2], 0).Should().Be("Pragmatic: Doohickey");
        fetches.Should().Be(1);
    }

    [Fact]
    public async Task Resolve_WithLazyRows_APartialFromTheProviderInARowIsFetchedBeforeTheModelIsReturned()
    {
        var provider = new YieldingPartials(new DocumentPartialTemplate
        {
            Name = "line",
            Content = [new TextTemplate { Content = "{{item.name}}!" }],
        });
        var template = Table(new TableCellTemplate { Content = [new PartialTemplate { Name = "line" }] });

        var model = await new DocumentTemplateResolver().WithPartialProvider(provider).WithLazyRows()
            .ResolveAsync(template, Data());

        provider.Requests.Should().Be(1);
        Text(TableOf(model).Rows[0], 0).Should().Be("Widget!");
        provider.Requests.Should().Be(1);
    }

    [Fact]
    public async Task Resolve_WithLazyRows_AnErrorInARowSurfacesWhenTheRowIsRead()
    {
        var model = await new DocumentTemplateResolver().WithLazyRows()
            .ResolveAsync(Table(Cell("{{item.name | nosuchpipe}}")), Data());
        var rows = TableOf(model).Rows;

        var read = () => rows[0];

        read.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("nosuchpipe");
    }

    private static TemplateDataContext Data() => new TemplateDataContext().AddSource("items", Items);

    private static TableCellTemplate Cell(string text) => new() { Content = [new TextTemplate { Content = text }] };

    private static DocumentTemplate Table(params TableCellTemplate[] cells) => new()
    {
        Pages = [new DocumentPageTemplate { Content = [new TableTemplate { DataSource = "items", RowTemplate = new TableRowTemplate { Cells = cells } }] }],
    };

    private static TableNode TableOf(DocumentModel model) => model.Pages[0].Content[0].Should().BeOfType<TableNode>().Subject;

    private static string Text(TableRow row, int cell) =>
        string.Concat(row.Cells[cell].Content.OfType<TextNode>().Select(t => t.Content));

    private static List<string> Texts(TableNode table) =>
        [.. table.Rows.Select(row => string.Join('|', row.Cells.Select((_, i) => Text(row, i))))];

    private sealed class CountingPipe : ITemplatePipe
    {
        public int Executions { get; private set; }

        public string Name => "counted";

        public object? Execute(object? input, IReadOnlyList<string> args, CultureInfo culture)
        {
            Executions++;
            return input;
        }
    }

    /// <summary>A provider that never answers synchronously, as one reading a database would not.</summary>
    private sealed class YieldingPartials(DocumentPartialTemplate partial) : IDocumentPartialProvider
    {
        public int Requests { get; private set; }

        public async ValueTask<DocumentPartialTemplate?> GetAsync(string name, CancellationToken ct = default)
        {
            await Task.Yield();
            Requests++;
            return name == partial.Name ? partial : null;
        }
    }
}
