using Pragmatic.Documents.Model;
using Pragmatic.Documents.Templates.Nodes;
using Pragmatic.Documents.Templating.Data;
using Pragmatic.Testing.Assertions;
using Xunit.Abstractions;

namespace Pragmatic.Documents.Templates.Tests;

/// <summary>
///     The point of <see cref="DocumentTemplateResolver.WithLazyRows" />: a resolved model whose table is bound to a
///     thousand items holds no row until one is read, where the materialised model holds all of them.
/// </summary>
/// <remarks>
///     Measured on the managed heap after a full collection, with the model alive: the model is managed objects and
///     nothing else, and the collection removes what resolving allocated and dropped. Kept out of the parallel run, so
///     another test's objects do not land between the two readings.
/// </remarks>
[Collection(nameof(ALazyTableHoldsNoRowsTests))]
[CollectionDefinition(nameof(ALazyTableHoldsNoRowsTests), DisableParallelization = true)]
public sealed class ALazyTableHoldsNoRowsTests(ITestOutputHelper output)
{
    private const int Rows = 1_000;
    private const int Readings = 5;

    [Fact]
    public async Task Resolve_AThousandRows_TheLazyModelHoldsAFractionOfTheMaterialisedOne()
    {
        var data = Data();
        var template = Template();

        var eager = await Held(() => new DocumentTemplateResolver().ResolveAsync(template, data));
        var lazy = await Held(() => new DocumentTemplateResolver().WithLazyRows().ResolveAsync(template, data));

        output.WriteLine($"{Rows:N0} rows: the materialised model holds {eager:N0} bytes, the lazy one {lazy:N0}");
        eager.Should().BeGreaterThan(Rows * 500L, "a row of ten cells is several hundred bytes of nodes and strings");
        lazy.Should().BeLessThan(eager / 20, "the lazy model holds the table and a reference to the items, no row");
    }

    /// <summary>
    ///     The least of <see cref="Readings" /> readings. The heap counts every thread's objects, and on a CI runner
    ///     something else allocated about 105 KB between two readings once (a lazy model read as 106,208 bytes, where
    ///     it holds about 700): another allocation can only add to a reading, so the least one is the model's.
    /// </summary>
    private static async Task<long> Held(Func<ValueTask<DocumentModel>> resolve)
    {
        // Once first, so what the first resolve builds and keeps (parsed expressions, caches) is not counted.
        await resolve();
        var least = long.MaxValue;
        for (var reading = 0; reading < Readings; reading++)
            least = Math.Min(least, await OneReading(resolve));

        return least;
    }

    // A method of its own: a local of an async method lives in its state machine, so a model read in the loop above
    // would still be alive when the next reading takes its "before", and the difference would come out as nothing.
    private static async Task<long> OneReading(Func<ValueTask<DocumentModel>> resolve)
    {
        var before = GC.GetTotalMemory(forceFullCollection: true);
        var model = await resolve();
        var after = GC.GetTotalMemory(forceFullCollection: true);
        GC.KeepAlive(model);
        return after - before;
    }

    private static TemplateDataContext Data()
    {
        var items = Enumerable.Range(1, Rows)
            .Select(i => (object?)new Dictionary<string, object?>
            {
                ["number"] = i,
                ["sku"] = $"SKU-{i:D5}",
                ["description"] = $"Line item {i} of the quarterly shipment",
                ["quantity"] = 1 + i % 12,
            })
            .ToList();
        return new TemplateDataContext().AddSource("lines", items);
    }

    private static DocumentTemplate Template()
    {
        string[] cells =
        [
            "{{item.number}}", "{{item.sku}}", "{{item.description}}", "{{item.quantity}}", "{{item.quantity * 2}}",
            "{{item.sku}}-{{item.number}}", "{{item.description}}", "{{item.quantity > 6 ? \"many\" : \"few\"}}",
            "{{item.number}}", "{{item.sku}}",
        ];
        return new DocumentTemplate
        {
            Pages =
            [
                new DocumentPageTemplate
                {
                    Content =
                    [
                        new TableTemplate
                        {
                            DataSource = "lines",
                            RowTemplate = new TableRowTemplate
                            {
                                Cells = [.. cells.Select(c => new TableCellTemplate { Content = [new TextTemplate { Content = c }] })],
                            },
                        },
                    ],
                },
            ],
        };
    }
}
