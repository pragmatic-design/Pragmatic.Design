namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>One of the thread pool's share of an <see cref="Av1ParallelRunner" />'s items: kept, so queueing it allocates nothing.</summary>
internal sealed class Av1ParallelWorker(Av1ParallelRunner runner, int index) : IThreadPoolWorkItem
{
    public void Execute() => runner.Work(index);
}
