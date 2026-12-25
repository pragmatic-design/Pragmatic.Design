using System.Diagnostics;
using System.Globalization;
using Pragmatic.Documents.Benchmarks.Competitors;
using Pragmatic.Documents.Pdf;

namespace Pragmatic.Documents.Benchmarks;

/// <summary>
///     How much memory one page operation holds at its peak, managed and native: the native library allocates
///     outside the GC, where BenchmarkDotNet's <c>Allocated</c> sees only the array it returns (#851).
/// </summary>
/// <remarks>
///     <c>pages-memory</c> runs each engine and operation in a process of its own (<c>pages-memory-one</c>). The
///     child reads the inputs, runs the operation ten times so code and pools are warm, collects fully, then runs
///     it once more while a thread samples the process's working set every millisecond, and reports the peak
///     above the working set before that run; then it runs the operation a hundred times with no collection
///     forced and reports the peak above the working set before those. A sample is a lower bound: a spike shorter
///     than a millisecond can fall between two.
/// </remarks>
public static class PageOperationMemory
{
    // "none" runs nothing: its peak is what the measure itself costs (the sampling thread, the process queries).
    private static readonly string[] Engines = ["none", "native", "managed"];
    private static readonly string[] Operations = ["count", "split", "merge"];
    private const int Repetitions = 100;

    // A single process's working set peak moved by a factor of two between runs for the native engine: one is not a measure.
    private const int Processes = 5;

    public static void RunAll()
    {
        var self = Environment.ProcessPath
            ?? throw new InvalidOperationException("The process path is unknown, so the measure cannot start a child.");

        Console.WriteLine($"Median of {Processes} processes each, [lowest – highest]; bytes.");
        Console.WriteLine();
        Console.WriteLine($"| Operation | Engine | Output | One run after a full collection: working set peak | Its managed heap peak | {Repetitions} runs in a row: working set peak | Managed bytes held at most (allocated + pool peak) |");
        Console.WriteLine("|---|---|---:|---:|---:|---:|---:|");
        foreach (var operation in Operations)
        {
            foreach (var engine in Engines)
            {
                var runs = new long[Processes][];
                for (var p = 0; p < Processes; p++)
                    runs[p] = Measure(self, engine, operation);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"| {operation} | {engine} | {runs[0][0]:N0} | {Spread(runs, 1)} | {Spread(runs, 2)} | {Spread(runs, 3)} | {Spread(runs, 4)} |"));
            }
        }
    }

    private static long[] Measure(string self, string engine, string operation)
    {
        var child = Process.Start(new ProcessStartInfo(self)
        {
            ArgumentList = { "pages-memory-one", engine, operation },
            RedirectStandardOutput = true,
            UseShellExecute = false,
        }) ?? throw new InvalidOperationException($"The {engine} {operation} measure did not start.");

        var line = child.StandardOutput.ReadToEnd().Trim();
        child.WaitForExit();
        if (child.ExitCode != 0)
            throw new InvalidOperationException($"The {engine} {operation} measure failed: {line}");
        return Array.ConvertAll(line.Split(' '), field => long.Parse(field, CultureInfo.InvariantCulture));
    }

    private static string Spread(long[][] runs, int column)
    {
        var values = Array.ConvertAll(runs, run => run[column]);
        Array.Sort(values);
        return string.Create(CultureInfo.InvariantCulture, $"{values[values.Length / 2]:N0} [{values[0]:N0} – {values[^1]:N0}]");
    }

    public static void RunOne(string engine, string operation)
    {
        var typst = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "typst-1000.pdf"));
        var migraDoc = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "migradoc-1000.pdf"));
        Func<long> run = (engine, operation) switch
        {
            ("none", _) => () => 0,
            ("native", "count") => () => NativePageOperations.PageCount(typst),
            ("native", "split") => () => NativePageOperations.Split(typst, 10, 40).LongLength,
            ("native", "merge") => () => NativePageOperations.Merge([typst, migraDoc]).LongLength,
            ("managed", "count") => () => PdfOperations.GetPageCount(typst),
            ("managed", "split") => () => PdfOperations.Split(typst, 10, 40).LongLength,
            ("managed", "merge") => () => PdfOperations.Merge(typst, migraDoc).LongLength,
            _ => throw new ArgumentOutOfRangeException(nameof(operation), $"{engine} {operation}"),
        };

        using var rentals = new ArrayPoolRentals();
        for (var i = 0; i < 10; i++)
            run();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);

        // The sampler runs, and has taken its first samples, before the baseline: its own start (a thread's stack, the
        // first query of the working set) is then part of the baseline and not of the operation's peak.
        long peakSet = 0, peakHeap = 0, samples = 0;
        var stop = false;
        var sampler = new Thread(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                InterlockedMax(ref peakSet, Environment.WorkingSet);
                InterlockedMax(ref peakHeap, GC.GetTotalMemory(forceFullCollection: false));
                Interlocked.Increment(ref samples);
                Thread.Sleep(1);
            }
        }) { IsBackground = true };
        sampler.Start();
        while (Interlocked.Read(ref samples) < 50)
            Thread.Sleep(1);

        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        var startSet = Environment.WorkingSet;
        var startHeap = GC.GetTotalMemory(forceFullCollection: false);
        Interlocked.Exchange(ref peakSet, startSet);
        Interlocked.Exchange(ref peakHeap, startHeap);

        // Every byte the run allocates on the managed heap, dead or alive, plus the most it held rented from the pool:
        // an upper bound of what it holds at once, set against the native allocator's exact count.
        rentals.Reset();
        var allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
        var output = run();
        var heldAtMost = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore + rentals.Peak;
        InterlockedMax(ref peakSet, Environment.WorkingSet);
        InterlockedMax(ref peakHeap, GC.GetTotalMemory(forceFullCollection: false));
        var onePeak = peakSet - startSet;
        var oneHeap = peakHeap - startHeap;

        // Then a run of operations with no collection forced, as a process doing this work all day: a forced
        // compacting collection gives the managed heap's free pages back, and the first run after it pays to touch
        // them again, which a native allocator keeping its free memory never does.
        var loopStart = Environment.WorkingSet;
        Interlocked.Exchange(ref peakSet, loopStart);
        for (var i = 0; i < Repetitions; i++)
            run();
        InterlockedMax(ref peakSet, Environment.WorkingSet);
        var loopPeak = peakSet - loopStart;
        Volatile.Write(ref stop, true);
        sampler.Join();

        // The parent gathers these from every process: output size, the three peaks, the managed upper bound.
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{(operation == "count" ? 0 : output)} {onePeak} {oneHeap} {loopPeak} {heldAtMost}"));
    }

    private static void InterlockedMax(ref long target, long value)
    {
        var current = Interlocked.Read(ref target);
        while (value > current)
        {
            var seen = Interlocked.CompareExchange(ref target, value, current);
            if (seen == current)
                return;
            current = seen;
        }
    }
}
