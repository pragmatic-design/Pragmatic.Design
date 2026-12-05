using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using Pragmatic.Imaging.Benchmarks.Pipelines;
using Pragmatic.Imaging.Benchmarks.Workload;
using Pragmatic.Imaging.Codecs.Png;

namespace Pragmatic.Imaging.Benchmarks;

/// <summary>
///     A process's question: how far does the working set rise over N decodes, one after another, from a cold start? The managed codecs
///     pay for their JIT once per process, the native library was compiled ahead of time, and neither the allocation ratchet nor
///     <see cref="ConcurrentMemory" /> (which runs the stage once before it measures) can see that cost (#1021).
/// </summary>
/// <remarks>
///     <para>
///         <c>memory-sequential [N]</c> writes each input to a file, then runs every codec and engine in a process of its own
///         (<c>memory-sequential-one</c>), three times: with the runtime as it ships; with <c>DOTNET_TieredPGO=0</c>, where a hot method
///         is compiled twice instead of three times; and with <c>DOTNET_TieredCompilation=0</c>, where every method is compiled once,
///         fully optimised. The child reads the file, takes its floor before anything is decoded (the native library is not loaded yet
///         either), then decodes it N times while a thread samples the working set and the managed heap every millisecond. N is 100 by
///         default, about where dynamic PGO stops recompiling.
///     </para>
///     <para>
///         It prints the peak above the floor, the working set above it after the last decode (the native library frees its pixels,
///         the managed codecs keep theirs pooled for the next image), the managed heap's peak and what a full collection leaves of it,
///         and how many methods the JIT compiled and how much IL, so a run says whether the code was jitted.
///     </para>
///     <para>
///         The file is read once, not before every decode. Read every time, the input's arrays go to the large-object heap, which is
///         collected only with generation 2, and the peak becomes a reading of when the collector chose to run: the native decode's
///         managed heap peak moved between 6 and 19 MB from one run to the next for the same work. Read once, the input is the same
///         for every engine, and what moves is the codec. The child never touches <see cref="Fixtures" />, whose inputs are built
///         with SkiaSharp: the parent writes them, so the child's floor holds the runtime and nothing else. A sample is a lower bound
///         of the true peak.
///     </para>
/// </remarks>
public static class SequentialMemory
{
    private static readonly (string Codec, Func<byte[]> Input)[] Codecs =
    [
        ("jpeg", () => Fixtures.Jpeg4Mp),
        ("png", () => Fixtures.Png2Mp),
        ("webp-lossy", () => Fixtures.WebPLossy4Mp),
        ("webp-lossless", () => Fixtures.WebPLossless2Mp),
    ];

    private static readonly string[] Engines = ["native", "managed"];

    private static readonly (string Name, string? Variable)[] Runtimes =
    [
        ("default", null),
        ("no PGO", "DOTNET_TieredPGO"),
        ("no tiers", "DOTNET_TieredCompilation"),
    ];

    public static void RunAll(int decodes)
    {
        var self = Environment.ProcessPath
            ?? throw new InvalidOperationException("The process path is unknown, so the measure cannot start a child.");
        var folder = Directory.CreateTempSubdirectory("pragmatic-imaging-memory-");
        try
        {
            Console.WriteLine(
                "| Codec | Engine | Runtime | Decodes | Peak above floor | After the last | Managed heap peak | Managed heap kept | Methods jitted | IL jitted |");
            Console.WriteLine("|---|---|---|---:|---:|---:|---:|---:|---:|---:|");
            foreach (var (codec, input) in Codecs)
            {
                var path = Path.Combine(folder.FullName, codec);
                File.WriteAllBytes(path, input());
                foreach (var engine in Engines)
                {
                    foreach (var runtime in Runtimes)
                        Console.WriteLine(RunChild(self, codec, engine, path, decodes, runtime));
                }
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static string RunChild(string self, string codec, string engine, string path, int decodes, (string Name, string? Variable) runtime)
    {
        var start = new ProcessStartInfo(self)
        {
            ArgumentList = { "memory-sequential-one", codec, engine, path, decodes.ToString(CultureInfo.InvariantCulture), runtime.Name },
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        if (runtime.Variable is not null)
            start.Environment[runtime.Variable] = "0";

        using var child = Process.Start(start) ?? throw new InvalidOperationException($"The {engine} {codec} measure did not start.");
        var line = child.StandardOutput.ReadToEnd().Trim();
        child.WaitForExit();
        if (child.ExitCode != 0)
            throw new InvalidOperationException($"The {engine} {codec} measure failed: {line}");
        return line;
    }

    public static void RunOne(string codec, string engine, string path, int decodes, string runtime)
    {
        var decode = Pick(codec, engine);
        var encoded = File.ReadAllBytes(path);
        using var process = Process.GetCurrentProcess();

        // The instrument is jitted before the floor. On Linux a sample reads /proc through code the runtime tiers up after enough
        // calls, so left cold it compiles during the measure, and more of it the longer the decodes take: the slower engine was
        // charged for the sampler's JIT.
        var warm = Stopwatch.StartNew();
        while (warm.ElapsedMilliseconds < 2000)
        {
            process.Refresh();
            _ = process.WorkingSet64;
            _ = GC.GetTotalMemory(forceFullCollection: false);
            Thread.Sleep(1);
        }

        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        process.Refresh();
        var floor = process.WorkingSet64;
        var floorHeap = GC.GetTotalMemory(forceFullCollection: false);
        var peak = floor;
        var peakHeap = floorHeap;
        using var stop = new CancellationTokenSource();
        var sampler = new Thread(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                process.Refresh();
                peak = Math.Max(peak, process.WorkingSet64);
                peakHeap = Math.Max(peakHeap, GC.GetTotalMemory(forceFullCollection: false));
                Thread.Sleep(1);
            }
        }) { IsBackground = true };

        sampler.Start();
        for (var i = 0; i < decodes; i++)
            decode(encoded);
        stop.Cancel();
        sampler.Join();
        process.Refresh();
        var after = process.WorkingSet64;
        peak = Math.Max(peak, after);
        peakHeap = Math.Max(peakHeap, GC.GetTotalMemory(forceFullCollection: false));
        var kept = GC.GetTotalMemory(forceFullCollection: true);

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"| {codec} | {engine} | {runtime} | {decodes} | {Megabytes(peak - floor)} | {Megabytes(after - floor)} | {Megabytes(peakHeap - floorHeap)} | {Megabytes(kept - floorHeap)} | {JitInfo.GetCompiledMethodCount():N0} | {JitInfo.GetCompiledILBytes():N0} B |"));
    }

    private static string Megabytes(long bytes) => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1048576.0:0.0} MB");

    private static Action<byte[]> Pick(string codec, string engine) => (codec, engine) switch
    {
        (_, "native") => encoded => NativePipeline.Decode(encoded),
        ("jpeg", "managed") => encoded => ManagedPipeline.Decode(encoded),
        ("png", "managed") => encoded => PngDecoder.Decode(encoded).Dispose(),
        ("webp-lossy" or "webp-lossless", "managed") => encoded => ManagedPipeline.DecodeWebP(encoded),
        _ => throw new ArgumentException($"Unknown codec or engine: {codec} {engine}."),
    };
}
