using BenchmarkDotNet.Running;
using Pragmatic.Documents.Benchmarks;

// `verify` runs the setup checks of every benchmark and times nothing: the two data paths resolve the same
// document, the PDF is one, and both XLSX writers write the same cells. Anything else goes to BenchmarkDotNet.
if (args is ["verify"])
{
    new TemplateRenderBenchmarks().Setup();
    new SpreadsheetRenderBenchmarks().Setup();
    new PageOperationBenchmarks().Setup();
    new ReaderBenchmarks().Setup();
    Console.WriteLine("Both data paths resolve the same document, both writers the same sheet, the page operations the pages expected, and the reader text on every page.");
    return;
}

// `pages-memory` measures the peak memory of one page operation, each in a process of its own
// (`pages-memory-one <engine> <operation>` is that child): BenchmarkDotNet counts bytes allocated, not bytes alive at once.
if (args is ["pages-memory"])
{
    PageOperationMemory.RunAll();
    return;
}

if (args is ["pages-memory-one", var engine, var operation])
{
    PageOperationMemory.RunOne(engine, operation);
    return;
}

// `memory` measures the peak memory of one render as the report grows, each size in a process of its own
// (`memory-one <format> <rows>` is that child). It is a measure, not a benchmark: BenchmarkDotNet counts bytes
// allocated per call, not bytes alive at once.
if (args is ["memory"])
{
    PeakMemory.RunAll();
    return;
}

if (args is ["memory-one", var format, var rows])
{
    PeakMemory.RunOne(format, int.Parse(rows, System.Globalization.CultureInfo.InvariantCulture));
    return;
}

BenchmarkSwitcher.FromAssembly(typeof(TemplateRenderBenchmarks).Assembly).Run(args);
