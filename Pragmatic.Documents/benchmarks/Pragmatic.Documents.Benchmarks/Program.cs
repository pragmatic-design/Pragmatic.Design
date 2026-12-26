using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Order;
using BenchmarkDotNet.Running;
using Pragmatic.Documents.Benchmarks;

// `verify` runs the setup checks of every benchmark and times nothing: the two data paths resolve the same
// document, the PDF is one, and both XLSX writers write the same cells. Anything else goes to BenchmarkDotNet.
if (args is ["verify"])
{
    new TemplateRenderBenchmarks().Setup();
    new SpreadsheetRenderBenchmarks().Setup();
    new PageOperationBenchmarks().Setup();
    Console.WriteLine("Both data paths resolve the same document, both writers the same sheet, and both PDF engines the same pages.");
    return;
}

// `pages-memory` measures the peak memory of one page operation, managed and native, each in a process of its own
// (`pages-memory-one <engine> <operation>` is that child): the native side allocates where BenchmarkDotNet cannot see.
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

// `pages-alphabetical` runs the page operations managed first: the default order runs the native rows first, as they
// are declared, and the two runs together show whether going second helps either side.
if (args is ["pages-alphabetical", .. var rest])
{
    var config = DefaultConfig.Instance.WithOrderer(new DefaultOrderer(SummaryOrderPolicy.Declared, MethodOrderPolicy.Alphabetical));
    BenchmarkRunner.Run<PageOperationBenchmarks>(config, rest);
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
