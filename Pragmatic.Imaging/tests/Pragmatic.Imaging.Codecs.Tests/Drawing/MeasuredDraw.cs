using System.Runtime;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     What a draw allocated on this thread, with what the runtime did while it ran: the methods compiled, on this thread
///     and in the process, and the collections. A test that expects zero puts <see cref="Context" /> in its failure.
/// </summary>
/// <remarks>
///     The stroke allocated 1272 bytes once in the merge queue (2026-12-28) and could not be made to again: not after a
///     forced collection, not with tier-up and on-stack replacement forced, in Debug or in Release. The next failure says
///     which of those it was, or that it was none of them. The counters are read outside the measured span, and reading
///     them allocates nothing.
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

    /// <summary>Runs <paramref name="draw" /> <paramref name="times" /> times and says what each run allocated.</summary>
    public static string WarmUp(Action draw, int times)
    {
        var allocated = new long[times];
        for (var i = 0; i < times; i++)
            allocated[i] = Of(draw).Allocated;
        return $"the draws before it allocated {string.Join(", ", allocated)} bytes";
    }
}
