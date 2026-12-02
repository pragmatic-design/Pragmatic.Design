using System.Diagnostics;
using System.Globalization;
using Pragmatic.Imaging.Benchmarks.Pipelines;
using Pragmatic.Imaging.Benchmarks.Workload;

namespace Pragmatic.Imaging.Benchmarks;

/// <summary>
///     A server's question: how much does the process grow when N uploads are processed at once? What the allocation ratchet cannot
///     see, since it counts bytes allocated per call, not bytes alive at once, and a pooled buffer that one warm call keeps around cannot
///     cover N concurrent ones (#988).
/// </summary>
/// <remarks>
///     <para>
///         <c>memory-concurrent [N …]</c> runs every engine, stage and N in a process of its own (<c>memory-concurrent-one</c>), so no measure
///         inherits another's heap. The child runs the stage once, so JIT and first-use caches are paid, collects fully, then starts N threads
///         on a gate and releases them together, while a thread samples the working set and the managed heap every millisecond. It prints the
///         peak above the floor before the release, divided by N.
///     </para>
///     <para>
///         A sample is a lower bound of the true peak: a spike shorter than a millisecond can fall between two. The engines are
///         <c>native</c>, the Rust library called directly; <c>codecs</c>, the managed core stage by stage, as the timed benchmarks call it
///         (<see cref="ManagedPipeline" />); and <c>pipeline</c>, <see cref="ImagePipeline" /> as an application calls it.
///     </para>
/// </remarks>
public static class ConcurrentMemory
{
    // "loadthumbnail" is ImagePipeline.LoadThumbnail, which only has the thumbnail stages; "converter" is ImageConverter.Thumbnail into
    // a JPEG, decoded, resized and encoded in one pass, which only has the last.
    private static readonly string[] Engines = ["native", "codecs", "pipeline", "loadthumbnail", "converter"];
    private static readonly string[] Stages = ["decode", "thumbnail", "thumbnail+encode", "png"];

    public static void RunAll(IReadOnlyList<int> concurrencies)
    {
        var self = Environment.ProcessPath
            ?? throw new InvalidOperationException("The process path is unknown, so the measure cannot start a child.");

        Console.WriteLine("| Engine | Stage | N | Working set peak above floor, per operation | Managed heap peak above floor, per operation |");
        Console.WriteLine("|---|---|---:|---:|---:|");
        foreach (var stage in Stages)
        {
            foreach (var engine in Engines)
            {
                if (engine == "loadthumbnail" && !stage.StartsWith("thumbnail", StringComparison.Ordinal))
                    continue;
                if (engine == "converter" && stage != "thumbnail+encode")
                    continue;
                foreach (var concurrency in concurrencies)
                {
                    var child = Process.Start(new ProcessStartInfo(self)
                    {
                        ArgumentList = { "memory-concurrent-one", engine, stage, concurrency.ToString(CultureInfo.InvariantCulture) },
                        RedirectStandardOutput = true,
                        UseShellExecute = false,
                    }) ?? throw new InvalidOperationException($"The {engine} {stage} measure did not start.");

                    var line = child.StandardOutput.ReadToEnd().Trim();
                    child.WaitForExit();
                    if (child.ExitCode != 0)
                        throw new InvalidOperationException($"The {engine} {stage} {concurrency} measure failed: {line}");

                    Console.WriteLine(line);
                }
            }
        }
    }

    public static void RunOne(string engine, string stage, int concurrency)
    {
        var action = Pick(engine, stage, Fixtures.Jpeg4Mp, Fixtures.Png2Mp);

        action();
        FullCollect();

        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var floorWorkingSet = process.WorkingSet64;
        var floorHeap = GC.GetTotalMemory(forceFullCollection: false);
        var peakWorkingSet = floorWorkingSet;
        var peakHeap = floorHeap;

        using var stop = new CancellationTokenSource();
        var sampler = new Thread(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                process.Refresh();
                peakWorkingSet = Math.Max(peakWorkingSet, process.WorkingSet64);
                peakHeap = Math.Max(peakHeap, GC.GetTotalMemory(forceFullCollection: false));
                Thread.Sleep(1);
            }
        }) { IsBackground = true };

        sampler.Start();
        var workers = new Thread[concurrency];
        using var gate = new ManualResetEventSlim(false);
        for (var i = 0; i < concurrency; i++)
        {
            workers[i] = new Thread(() =>
            {
                gate.Wait();
                action();
            });
            workers[i].Start();
        }

        gate.Set();
        foreach (var worker in workers)
            worker.Join();
        process.Refresh();
        peakWorkingSet = Math.Max(peakWorkingSet, process.WorkingSet64);
        peakHeap = Math.Max(peakHeap, GC.GetTotalMemory(forceFullCollection: false));
        stop.Cancel();
        sampler.Join();

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"| {engine} | {stage} | {concurrency} | {(peakWorkingSet - floorWorkingSet) / concurrency:N0} | {(peakHeap - floorHeap) / concurrency:N0} |"));
    }

    private static Action Pick(string engine, string stage, byte[] jpeg, byte[] png) => (engine, stage) switch
    {
        ("native", "decode") => () => NativePipeline.Decode(jpeg),
        ("native", "thumbnail") => () => NativePipeline.DecodeThumbnail(jpeg),
        ("native", "thumbnail+encode") => () => NativePipeline.DecodeThumbnailEncodeJpeg(jpeg),
        ("native", "png") => () => NativePipeline.DecodeEncodePng(png),
        ("codecs", "decode") => () => ManagedPipeline.Decode(jpeg),
        ("codecs", "thumbnail") => () => ManagedPipeline.DecodeThumbnail(jpeg),
        ("codecs", "thumbnail+encode") => () => ManagedPipeline.DecodeThumbnailEncodeJpeg(jpeg),
        ("codecs", "png") => () => ManagedPipeline.DecodeEncodePng(png),
        ("pipeline", "decode") => () => ImagePipeline.Load(jpeg).Dispose(),
        ("pipeline", "thumbnail") => () => Thumbnail(jpeg).Dispose(),
        ("pipeline", "thumbnail+encode") => () =>
        {
            using var thumbnail = Thumbnail(jpeg);
            thumbnail.Encode(ImageFormat.Jpeg, Fixtures.JpegQuality);
        },
        ("pipeline", "png") => () =>
        {
            using var image = ImagePipeline.Load(png);
            image.Encode(ImageFormat.Png);
        },
        ("loadthumbnail", "thumbnail") => () => LoadThumbnail(jpeg).Dispose(),
        ("loadthumbnail", "thumbnail+encode") => () =>
        {
            using var thumbnail = LoadThumbnail(jpeg);
            thumbnail.Encode(ImageFormat.Jpeg, Fixtures.JpegQuality);
        },
        ("converter", "thumbnail+encode") => () =>
            ImageConverter.Thumbnail(jpeg, Fixtures.ThumbnailWidth, Fixtures.ThumbnailHeight, ImageFormat.Jpeg, Fixtures.JpegQuality),
        _ => throw new ArgumentException($"Unknown engine or stage: {engine} {stage}."),
    };

    private static ImagePipeline Thumbnail(byte[] jpeg) => ImagePipeline.Load(jpeg).Thumbnail(Fixtures.ThumbnailWidth, Fixtures.ThumbnailHeight);

    private static ImagePipeline LoadThumbnail(byte[] jpeg) => ImagePipeline.LoadThumbnail(jpeg, Fixtures.ThumbnailWidth, Fixtures.ThumbnailHeight);

    private static void FullCollect()
    {
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
    }
}
