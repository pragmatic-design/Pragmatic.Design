using BenchmarkDotNet.Running;
using Pragmatic.Imaging.Comparison.Benchmarks;
using Pragmatic.Imaging.Comparison.Benchmarks.Drawing;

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
