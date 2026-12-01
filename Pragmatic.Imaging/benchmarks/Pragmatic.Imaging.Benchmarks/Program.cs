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

// `verify` checks that every engine computes what the benchmark names say, without timing anything: it
// throws, and exits non-zero, when one does not.
if (args is ["verify"])
{
    Verification.Run();
    Console.WriteLine("✅ Both engines computed what the benchmark names say.");
    return;
}

Verification.Run();
BenchmarkSwitcher.FromAssembly(typeof(UploadPathBenchmarks).Assembly).Run(args);
