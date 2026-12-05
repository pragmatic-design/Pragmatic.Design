using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Text;
using Pragmatic.Imaging.Benchmarks.Workload;
using Pragmatic.Imaging.Comparison.Benchmarks.Libraries;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Memory;

/// <summary>
///     A server's question about each library: how much memory does the process hold, and how many operations does it
///     finish, when N requests run a stage at once (#1048)? BenchmarkDotNet's <c>Allocated</c> counts managed memory only,
///     and SkiaSharp, Magick.NET and NetVips keep theirs in native code, so only the process's resident size compares them.
/// </summary>
/// <remarks>
///     <para>
///         <c>memory report.md [N …]</c> first checks every library's output, as the timed run does, then runs every
///         library, stage and N in a process of its own (<c>memory-one</c>), so no library's memory is counted against
///         another's. The parent writes the inputs to files and the child reads them: <see cref="Fixtures" /> encodes them
///         with SkiaSharp, which a child of another library must not load, and the child checks at the end that it loaded
///         none of the other libraries.
///     </para>
///     <para>
///         The child runs the stage once, so JIT and first-use buffers are paid and the output's size is known, collects,
///         and reads its resident size: the floor. It resets the kernel's peak there (Linux; see
///         <see cref="ResidentMemory" />), starts N threads on a gate, and releases them together; they take operations
///         from one counter until the fixed number is done, each output checked against the first one's size. The peak is
///         the kernel's, not a sample, and the throughput is the operations over the time from the release to the last.
///     </para>
///     <para>
///         Every library runs one thread per operation (Magick.NET's <c>ResourceLimits.Thread = 1</c>, NetVips'
///         <c>Concurrency = 1</c>, as in the timed run): the concurrency is the application's N requests, not the
///         library's own parallelism inside one. The garbage collector is the runtime's default for a console process,
///         which the report states.
///     </para>
/// </remarks>
public static class LibraryMemory
{
    private static readonly (string Name, string Title, int Operations)[] Stages =
    [
        ("pipeline", "Upload pipeline: decode the 4 MP JPEG, thumbnail into 400 x 300, encode at q85", 256),
        ("png", "PNG 2 MP round trip at zlib level 1, the level the module writes", 32),
    ];

    // What a library's assemblies and native modules are called, to find one loaded where it should not be.
    private static readonly (string Library, string Marker)[] Markers =
    [
        ("SkiaSharp", "skia"),
        ("Magick.NET", "magick"),
        ("NetVips", "vips"),
    ];

    public static void RunAll(string report, IReadOnlyList<int> concurrencies)
    {
        var self = Environment.ProcessPath
            ?? throw new InvalidOperationException("The process path is unknown, so the measure cannot start a child.");

        // The same check as before the timed run: no library is measured on an output that is wrong.
        var quality = ComparisonVerification.Run();
        Console.WriteLine(quality);

        var folder = Directory.CreateTempSubdirectory("pragmatic-imaging-comparison-memory-");
        try
        {
            var inputs = new Dictionary<string, string>
            {
                ["pipeline"] = Path.Combine(folder.FullName, "photo.jpg"),
                ["png"] = Path.Combine(folder.FullName, "screen.png"),
            };
            File.WriteAllBytes(inputs["pipeline"], Fixtures.Jpeg4Mp);
            File.WriteAllBytes(inputs["png"], Fixtures.Png2Mp);

            var text = new StringBuilder();
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"Resident memory and throughput, one process per row: {RuntimeInformationLine()}."));
            text.AppendLine();
            foreach (var (stage, title, operations) in Stages)
            {
                text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"### {title}, {operations} operations"));
                text.AppendLine();
                text.AppendLine("| Library | Workers | Floor (MB) | Peak (MB) | Peak above floor (MB) | Operations/s |");
                text.AppendLine("|---|---:|---:|---:|---:|---:|");
                foreach (var concurrency in concurrencies)
                {
                    foreach (var library in ImagingLibraries.Names)
                    {
                        var row = RunChild(self, library, stage, concurrency, operations, inputs[stage]);
                        Console.WriteLine(row);
                        text.AppendLine(row);
                    }
                }

                text.AppendLine();
            }

            var directory = Path.GetDirectoryName(Path.GetFullPath(report));
            if (directory is not null)
                Directory.CreateDirectory(directory);
            File.WriteAllText(report, text.ToString());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    public static void RunOne(string libraryName, string stage, int concurrency, int operations, string inputPath)
    {
        var input = File.ReadAllBytes(inputPath);
        using var library = ImagingLibraries.Create(libraryName);
        Func<byte[]> run = stage switch
        {
            "pipeline" => () => library.DecodeThumbnailEncodeJpeg(input),
            "png" => () => library.PngRoundTrip(input, fastest: true),
            _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "Not a stage this measure knows."),
        };

        var expected = run().Length;
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);

        var floor = ResidentMemory.Current();
        ResidentMemory.ResetPeak();

        var remaining = operations;
        var wrong = 0;
        using var gate = new ManualResetEventSlim(false);
        var workers = new Thread[concurrency];
        for (var i = 0; i < concurrency; i++)
        {
            workers[i] = new Thread(() =>
            {
                gate.Wait();
                while (Interlocked.Decrement(ref remaining) >= 0)
                {
                    if (run().Length != expected)
                        Interlocked.Increment(ref wrong);
                }
            });
            workers[i].Start();
        }

        var clock = Stopwatch.StartNew();
        gate.Set();
        foreach (var worker in workers)
            worker.Join();
        clock.Stop();
        var peak = ResidentMemory.Peak();

        if (wrong > 0)
            throw new InvalidOperationException($"{libraryName} {stage}: {wrong} of {operations} outputs were not {expected} bytes.");
        CheckAlone(libraryName);

        var note = ResidentMemory.PeakCoversTheMeasureOnly ? "" : " (peak of the whole process)";
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"| {libraryName} | {concurrency} | {Megabytes(floor)} | {Megabytes(peak)}{note} | {Megabytes(peak - floor)} | {operations / clock.Elapsed.TotalSeconds:N1} |"));
    }

    private static string RunChild(string self, string library, string stage, int concurrency, int operations, string input)
    {
        var start = new ProcessStartInfo(self)
        {
            ArgumentList =
            {
                "memory-one", library, stage,
                concurrency.ToString(CultureInfo.InvariantCulture), operations.ToString(CultureInfo.InvariantCulture), input,
            },
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        using var child = Process.Start(start) ?? throw new InvalidOperationException($"The {library} {stage} measure did not start.");
        var output = child.StandardOutput.ReadToEnd().Trim();
        child.WaitForExit();
        if (child.ExitCode != 0)
            throw new InvalidOperationException($"The {library} {stage} {concurrency} measure failed ({child.ExitCode}): {output}");
        return output;
    }

    // Each process holds one library: an assembly or a native module of another would be counted against this one.
    private static void CheckAlone(string library)
    {
        var loaded = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetName().Name ?? "").ToList();
        using (var process = Process.GetCurrentProcess())
        {
            foreach (ProcessModule module in process.Modules)
                loaded.Add(module.ModuleName);
        }

        foreach (var (other, marker) in Markers)
        {
            if (other == library)
                continue;
            var found = loaded.Where(name => name.Contains(marker, StringComparison.OrdinalIgnoreCase)).ToList();
            if (found.Count > 0)
                throw new InvalidOperationException($"The {library} measure loaded {other}: {string.Join(", ", found)}.");
        }
    }

    private static string RuntimeInformationLine() => string.Create(CultureInfo.InvariantCulture,
        $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription}, {Environment.ProcessorCount} logical processors, " +
        $".NET {Environment.Version}, {(GCSettings.IsServerGC ? "server" : "workstation")} GC" +
        $"{(GCSettings.LatencyMode == GCLatencyMode.Interactive ? ", concurrent" : "")}, peak " +
        $"{(ResidentMemory.PeakCoversTheMeasureOnly ? "VmHWM reset after the floor" : "PeakWorkingSet64 of the whole process")}");

    private static string Megabytes(long bytes) => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1048576.0:0.0}");
}
