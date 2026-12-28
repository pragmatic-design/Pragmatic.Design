using System.Runtime;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     What a draw allocated on this thread, with what the runtime did while it ran: the methods compiled, on this thread
///     and in the process, and the collections. A test that expects zero puts <see cref="Context" /> in its failure.
/// </summary>
/// <remarks>
///     The stroke allocated 1272 bytes once in the merge queue (2026-12-28), and 8136 the next time, with nothing allocated
///     by the draws before it, no method compiled on the thread and no collection: the counter of the thread, not the draw,
///     is the likely source, since it can be charged with the rest of an allocation block when the runtime stops the
///     thread for something other than a collection. That is not proved. What is proved is that a draw that allocates does
///     so every time it is drawn in the same state, so <see cref="Lowest" /> draws several times, putting the state back
///     before each, and keeps the lowest: one bad reading no longer fails the test, and a real allocation still does. The
///     counters are read outside the measured span, and reading them allocates nothing.
/// </remarks>
internal readonly record struct MeasuredDraw(long Allocated, string Context)
{
    public static MeasuredDraw Of(Action draw)
    {
        var (gen0, gen1, gen2) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
        var (onThread, inProcess) = (JitInfo.GetCompiledMethodCount(currentThread: true), JitInfo.GetCompiledMethodCount());

        var before = GC.GetAllocatedBytesForCurrentThread();
        draw();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        var compiledOnThread = JitInfo.GetCompiledMethodCount(currentThread: true) - onThread;
        var compiledInProcess = JitInfo.GetCompiledMethodCount() - inProcess;
        var collections = $"{GC.CollectionCount(0) - gen0}/{GC.CollectionCount(1) - gen1}/{GC.CollectionCount(2) - gen2}";
        return new MeasuredDraw(allocated,
            $"while it ran, {compiledOnThread} methods were compiled on this thread and {compiledInProcess} in the process, " +
            $"and the collections of generations 0/1/2 were {collections}");
    }

    /// <summary>
    ///     Draws up to <paramref name="times" /> times, running <paramref name="setUp" /> before each draw and outside what is
    ///     measured, and returns the first draw that allocated nothing, or the one that allocated least, with what each
    ///     allocated in its <see cref="Context" />.
    /// </summary>
    /// <remarks>
    ///     <paramref name="setUp" /> puts back the state the test is about, such as an empty shared pool: a draw that took
    ///     from it gave back what it took, and without it the second draw would find what the first one allocated.
    /// </remarks>
    public static MeasuredDraw Lowest(Action draw, int times, Action? setUp = null)
    {
        var allocated = new List<long>(times);
        var lowest = default(MeasuredDraw);
        for (var i = 0; i < times; i++)
        {
            setUp?.Invoke();
            var measured = Of(draw);
            allocated.Add(measured.Allocated);
            if (i == 0 || measured.Allocated < lowest.Allocated)
                lowest = measured;
            if (measured.Allocated == 0)
                break;
        }

        return lowest with { Context = $"{lowest.Context}; the {allocated.Count} draws measured allocated {string.Join(", ", allocated)} bytes" };
    }

    /// <summary>Runs <paramref name="draw" /> <paramref name="times" /> times and says what each run allocated.</summary>
    public static string WarmUp(Action draw, int times)
    {
        var allocated = new long[times];
        for (var i = 0; i < times; i++)
            allocated[i] = Of(draw).Allocated;
        return $"the draws before it allocated {string.Join(", ", allocated)} bytes";
    }
}
