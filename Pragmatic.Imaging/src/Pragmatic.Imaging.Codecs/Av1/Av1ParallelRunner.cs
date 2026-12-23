using System.Runtime.ExceptionServices;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     Runs the items of an <see cref="IAv1ParallelJob" /> on the calling thread and on as many thread pool workers as the
///     machine has cores, up to <see cref="MostWorkers" />, each taking the next item until none is left; returns when
///     every item is done.
/// </summary>
/// <remarks>
///     The workers are kept and queued as work items, and they wait on an event this runner keeps, as the frame's tiles
///     do (<see cref="Av1FrameEncoder" />): a run allocates nothing. The calling thread takes items too, so a run makes
///     progress even before a worker starts.
/// </remarks>
internal sealed class Av1ParallelRunner
{
    /// <summary>The most workers a run uses, the calling thread included.</summary>
    public const int MostWorkers = 32;

    private readonly List<Av1ParallelWorker> _workers = [];
    private readonly CountdownEvent _done = new(0);
    private IAv1ParallelJob? _job;
    private int _count;
    private int _next;
    private Exception? _failure;

    /// <summary>The workers a run of many items uses, the calling thread included.</summary>
    public static int Workers { get; } = Math.Clamp(Environment.ProcessorCount, 1, MostWorkers);

    /// <summary>Runs items 0 to <paramref name="count" /> less one of <paramref name="job" />.</summary>
    public void Run(IAv1ParallelJob job, int count)
    {
        var workers = Math.Min(Workers, count);
        if (workers <= 1)
        {
            for (var item = 0; item < count; item++)
                job.Run(0, item);
            return;
        }

        _job = job;
        _count = count;
        _next = 0;
        _failure = null;
        while (_workers.Count < workers - 1)
            _workers.Add(new Av1ParallelWorker(this, _workers.Count + 1));
        _done.Reset(workers - 1);
        for (var worker = 0; worker < workers - 1; worker++)
            ThreadPool.UnsafeQueueUserWorkItem(_workers[worker], preferLocal: false);

        try
        {
            Drain(0);
        }
        finally
        {
            // The workers read the job's buffers: none may outlive this call, even when the calling thread's items throw.
            _done.Wait();
            _job = null;
        }

        if (_failure is not null)
            ExceptionDispatchInfo.Throw(_failure);
    }

    /// <summary>A queued worker's share: items until none is left; a failure is kept for <see cref="Run" /> to throw.</summary>
    public void Work(int worker)
    {
        try
        {
            Drain(worker);
        }
        catch (Exception exception)
        {
            Interlocked.CompareExchange(ref _failure, exception, null);
            // The other workers stop taking items: the run has failed.
            Volatile.Write(ref _next, _count);
        }
        finally
        {
            _done.Signal();
        }
    }

    private void Drain(int worker)
    {
        var job = _job!;
        int item;
        while ((item = Interlocked.Increment(ref _next) - 1) < _count)
            job.Run(worker, item);
    }
}
