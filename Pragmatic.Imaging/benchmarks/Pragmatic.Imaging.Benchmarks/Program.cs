using System.Globalization;
using BenchmarkDotNet.Running;
using Pragmatic.Imaging.Benchmarks;

// `memory-concurrent [N …]` measures the peak memory of N simultaneous operations, each engine, stage and N in a child process
// (`memory-concurrent-one`); without numbers, N = 1, 8 and 32.
if (args is ["memory-concurrent", .. var counts])
{
    ConcurrentMemory.RunAll(counts.Length == 0 ? [1, 8, 32] : [.. counts.Select(c => int.Parse(c, CultureInfo.InvariantCulture))]);
    return;
}

if (args is ["memory-concurrent-one", var engine, var stage, var concurrency])
{
    ConcurrentMemory.RunOne(engine, stage, int.Parse(concurrency, CultureInfo.InvariantCulture));
    return;
}

// `memory-sequential [N]` measures how far the working set rises over N decodes from a cold start, JIT included, each codec and engine
// in a child process (`memory-sequential-one`), with dynamic PGO and tiered compilation on and off; without a number, N = 100.
if (args is ["memory-sequential", .. var decodes])
{
    SequentialMemory.RunAll(decodes.Length == 0 ? 100 : int.Parse(decodes[0], CultureInfo.InvariantCulture));
    return;
}

if (args is ["memory-sequential-one", var codec, var codecEngine, var path, var count, var runtime])
{
    SequentialMemory.RunOne(codec, codecEngine, path, int.Parse(count, CultureInfo.InvariantCulture), runtime);
    return;
}

// `jpeg2000-conformance <folder>` checks the managed JPEG 2000 decoder against the T.803 class 1 references that
// scripts/jpeg2000-conformance/fetch.mjs downloads into the folder, and exits non-zero when one is out of tolerance.
if (args is ["jpeg2000-conformance", var conformanceFolder])
{
    Environment.ExitCode = Jpeg2000Conformance.Run(conformanceFolder) == 0 ? 0 : 1;
    return;
}

// `verify` checks that every engine computes what the benchmark names say, without timing anything: it
// throws, and exits non-zero, when one does not.
if (args is ["verify"])
{
    Verification.Run();
    Console.WriteLine("✅ Both engines computed what the benchmark names say.");
    return;
}

// `sizes` prints the bytes each encoder writes for the same pixels, the managed codecs against SkiaSharp.
if (args is ["sizes"])
{
    EncodedSizes.Run();
    return;
}

Verification.Run();
BenchmarkSwitcher.FromAssembly(typeof(UploadPathBenchmarks).Assembly).Run(args);
