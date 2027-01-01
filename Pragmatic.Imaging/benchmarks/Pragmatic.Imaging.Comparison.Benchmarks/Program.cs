using System.Globalization;
using BenchmarkDotNet.Running;
using Pragmatic.Imaging.Comparison.Benchmarks;
using Pragmatic.Imaging.Comparison.Benchmarks.Drawing;
using Pragmatic.Imaging.Comparison.Benchmarks.Memory;

// `memory report.md [N …]` measures each library's resident memory and throughput under N concurrent operations, one
// process per library, stage and N (LibraryMemory), and writes the tables to the file; without numbers, N = 1, 4 and 16.
// `memory-one` is that child. Both come before the verification below, which loads every library: the parent runs it
// itself, and a child must hold one library only.
if (args is ["memory", var memoryReport, .. var counts])
{
    LibraryMemory.RunAll(memoryReport, counts.Length == 0 ? [1, 4, 16] : [.. counts.Select(c => int.Parse(c, CultureInfo.InvariantCulture))]);
    return;
}

if (args is ["memory-one", var library, var stage, var concurrency, var operations, var input])
{
    LibraryMemory.RunOne(library, stage, int.Parse(concurrency, CultureInfo.InvariantCulture), int.Parse(operations, CultureInfo.InvariantCulture), input);
    return;
}

// `jpeg2000-memory` counts one JPEG 2000 decode's native and managed memory, the managed decoder against OpenJPEG, under
// the counting allocator of Memory/CountingAllocator (Jpeg2000Memory): run it in that image, with this output at /app.
if (args is ["jpeg2000-memory"])
{
    Jpeg2000Memory.Run();
    return;
}

// `verify [report.md]` runs every library's every stage once and checks its output, without timing anything: it throws,
// and exits non-zero, when one is wrong. It prints the sizes and quality, and the drawing scenes' agreement with
// SkiaSharp, and writes them to the file when one is named. Any other arguments go to BenchmarkDotNet, after the same
// verification.
var quality = ComparisonVerification.Run() + Environment.NewLine + DrawingVerification.Run();
if (args.Length >= 1 && args[0] == "verify")
{
    Console.WriteLine(quality);
    if (args.Length >= 2)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(args[1]));
        if (folder is not null)
            Directory.CreateDirectory(folder);
        File.WriteAllText(args[1], quality);
    }
    Console.WriteLine("✅ Every library computed what the benchmark names say.");
    return;
}

Console.WriteLine(quality);
BenchmarkSwitcher.FromAssembly(typeof(LibraryComparisonBenchmarks).Assembly).Run(args);
