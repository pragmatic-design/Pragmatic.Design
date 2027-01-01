using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Runtime.InteropServices;
using ImageMagick;
using Pragmatic.Documents.Benchmarks;
using Pragmatic.Imaging.Benchmarks.Workload;
using Pragmatic.Imaging.Codecs;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Memory;

/// <summary>
///     The memory of one JPEG 2000 decode, the managed decoder against OpenJPEG through Magick.NET, counted the same way
///     for both (#1270): BenchmarkDotNet's <c>Allocated</c> sees the managed heap only, so it gave OpenJPEG 3.25 KB.
/// </summary>
/// <remarks>
///     <para>
///         <c>jpeg2000-memory</c> runs in the container of <c>CountingAllocator/Dockerfile</c>, where <c>counting.c</c> is
///         preloaded: every native allocation of the process goes through it, OpenJPEG's and ImageMagick's, and the
///         managed decoder's pixel planes too, which come from <see cref="System.Runtime.InteropServices.NativeMemory" /> through
///         <see cref="NativeBufferPool" />. A window opened on the decoding thread counts the bytes each block asks for,
///         and the table of live blocks gives the most held at once, exactly.
///     </para>
///     <para>
///         The managed heap is not in that count: the garbage collector takes its memory from the system in segments.
///         What the decode allocates there is read from <see cref="GC.GetAllocatedBytesForCurrentThread" />, and counted
///         as held from start to end, so a decoder's peak is its native peak plus every managed byte it allocated, plus
///         the most it held rented from the shared array pool: an upper bound, the same for both decoders. The pool of
///         native buffers keeps nothing during the measure, so every plane is a fresh allocation and is counted.
///     </para>
///     <para>
///         A third row is OpenJPEG without ImageMagick: <c>opj-count</c>, built in the same image from OpenJPEG 2.5.4's
///         source, decodes the same file under the same count in a process of its own.
///     </para>
///     <para>
///         From the repository's root:
///         <code>
///         dotnet publish Pragmatic.Imaging/benchmarks/Pragmatic.Imaging.Comparison.Benchmarks -c Release -o &lt;out&gt;
///         docker build -t pragmatic/counting-allocator Pragmatic.Imaging/benchmarks/Pragmatic.Imaging.Comparison.Benchmarks/Memory/CountingAllocator
///         docker run --rm -v &lt;out&gt;:/app:ro pragmatic/counting-allocator
///         </code>
///     </para>
///     <para>
///         Each decoder decodes each file three times first, so its code, tables and first-use buffers are paid outside
///         the window; each window then decodes one file, with the image disposed inside it, and must end with nothing
///         native left held. Both run on one thread (Magick.NET's <c>ResourceLimits.Thread = 1</c>), as in the timed run.
///     </para>
/// </remarks>
public static unsafe class Jpeg2000Memory
{
    private const string Library = "/usr/local/lib/libcounting.so";
    private const string OpenJpegAlone = "/usr/local/bin/opj-count";
    private const int Windows = 3;

    // Room for one decode's managed allocations (under 2 MB) and the runtime's, with no collection needed.
    private const long NoCollectionBudget = 64L * 1024 * 1024;
    private static readonly string[] Codings = ["lossy q50", "lossless"];

    public static void Run()
    {
        if (!NativeLibrary.TryLoad(Library, out var counting))
            throw new InvalidOperationException($"{Library} is not there: run this in the image of Memory/CountingAllocator/Dockerfile.");
        var begin = (delegate* unmanaged<void>)NativeLibrary.GetExport(counting, "counting_begin");
        var end = (delegate* unmanaged<long*, int>)NativeLibrary.GetExport(counting, "counting_end");

        ResourceLimits.Thread = 1;
        NativeBufferPool.RetainedLimitBytes = 0;
        NativeBufferPool.Clear();

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"One decode of the workload's {Fixtures.JpegWidth} x {Fixtures.JpegHeight} photo, {RuntimeInformation.OSDescription}, .NET {Environment.Version}, {MagickNET.Version}; bytes, the same in each of {Windows} windows unless a range is shown."));
        Console.WriteLine();
        Console.WriteLine("| Image | Decoder | Native allocated | Native blocks | Native peak | Managed allocated | Array pool peak | Allocated | Peak held (at most) |");
        Console.WriteLine("|---|---|---:|---:|---:|---:|---:|---:|---:|");

        using var rentals = new ArrayPoolRentals();
        foreach (var coding in Codings)
        {
            var file = Jpeg2000DecodeBenchmarks.Encode(Fixtures.Rgba4Mp, coding);
            Measure(coding, "Managed", () =>
            {
                using var pipeline = ImagePipeline.Load(file);
                return (int)pipeline.Width;
            });
            Measure(coding, "OpenJPEG (Magick.NET)", () =>
            {
                using var image = new MagickImage(file);
                return (int)image.Width;
            });
            MeasureOpenJpegAlone(coding, file);
        }

        void Measure(string coding, string decoder, Func<int> decode)
        {
            for (var i = 0; i < 3; i++)
                Check(decode());

            var windows = new long[Windows][];
            var native = stackalloc long[4];
            for (var w = 0; w < Windows; w++)
            {
                GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                rentals.Reset();
                // No collection inside the window: one would run on this thread, and the collector's own bookkeeping
                // would be counted as the decoder's.
                if (!GC.TryStartNoGCRegion(NoCollectionBudget))
                    throw new InvalidOperationException("The runtime did not open a region without collections.");
                var managedBefore = GC.GetAllocatedBytesForCurrentThread();
                begin();
                var width = decode();
                var overflowed = end(native);
                var managed = GC.GetAllocatedBytesForCurrentThread() - managedBefore;
                if (GCSettings.LatencyMode != GCLatencyMode.NoGCRegion)
                    throw new InvalidOperationException($"{decoder} {coding}: a collection ran inside the window.");
                GC.EndNoGCRegion();
                Check(width);
                if (overflowed != 0)
                    throw new InvalidOperationException($"{decoder} {coding}: the counting table filled, so the count is short.");
                if (native[2] != 0)
                    throw new InvalidOperationException($"{decoder} {coding}: {native[2]} native bytes are still held after the image was disposed.");
                windows[w] = [native[0], native[1], native[3], managed, rentals.Peak];
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"| {coding} | {decoder} | {Column(windows, r => r[0])} | {Column(windows, r => r[1])} | {Column(windows, r => r[2])} | {Column(windows, r => r[3])} | {Column(windows, r => r[4])} | {Column(windows, r => r[0] + r[3])} | {Column(windows, r => r[2] + r[3] + r[4])} |"));
        }
    }

    // OpenJPEG without ImageMagick: opj-count decodes the same file in a process of its own, one line per window, the
    // first a warm-up as the others' are. It has no managed heap and rents from no pool.
    private static void MeasureOpenJpegAlone(string coding, byte[] file)
    {
        var path = Path.Combine(Path.GetTempPath(), "jpeg2000-memory.jp2");
        File.WriteAllBytes(path, file);
        var start = new ProcessStartInfo(OpenJpegAlone)
        {
            ArgumentList = { path, (Windows + 1).ToString(CultureInfo.InvariantCulture) },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var child = Process.Start(start) ?? throw new InvalidOperationException($"{OpenJpegAlone} did not start.");
        var output = child.StandardOutput.ReadToEnd();
        var error = child.StandardError.ReadToEnd();
        child.WaitForExit();
        if (child.ExitCode != 0)
            throw new InvalidOperationException($"{OpenJpegAlone} {coding} failed ({child.ExitCode}): {error}");

        var windows = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(line => Array.ConvertAll(line.Split(' '), field => long.Parse(field, CultureInfo.InvariantCulture)))
            .ToArray();
        if (windows.Length != Windows)
            throw new InvalidOperationException($"{OpenJpegAlone} {coding} gave {windows.Length} windows, not {Windows}: {output}");
        foreach (var window in windows)
        {
            Check((int)window[4]);
            if (window[2] != 0)
                throw new InvalidOperationException($"OpenJPEG {coding}: {window[2]} native bytes are still held after the image was destroyed.");
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"| {coding} | OpenJPEG 2.5.4 alone | {Column(windows, r => r[0])} | {Column(windows, r => r[1])} | {Column(windows, r => r[3])} | 0 | 0 | {Column(windows, r => r[0])} | {Column(windows, r => r[3])} |"));
    }

    private static void Check(int width)
    {
        if (width != Fixtures.JpegWidth)
            throw new InvalidOperationException($"A decode gave a width of {width}, not {Fixtures.JpegWidth}.");
    }

    private static string Column(long[][] windows, Func<long[], long> value)
    {
        var values = windows.Select(value).ToArray();
        var (low, high) = (values.Min(), values.Max());
        return low == high
            ? string.Create(CultureInfo.InvariantCulture, $"{low:N0}")
            : string.Create(CultureInfo.InvariantCulture, $"{low:N0} – {high:N0}");
    }
}
