namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>Work <see cref="Av1ParallelRunner" /> spreads over its workers: items that read and write nothing in common.</summary>
internal interface IAv1ParallelJob
{
    /// <summary>
    ///     Does item <paramref name="item" /> on worker <paramref name="worker" />, from 0 to
    ///     <see cref="Av1ParallelRunner.MostWorkers" /> less one: no two items run on the same worker at once, so what the
    ///     job keeps per worker is the worker's alone.
    /// </summary>
    void Run(int worker, int item);
}
