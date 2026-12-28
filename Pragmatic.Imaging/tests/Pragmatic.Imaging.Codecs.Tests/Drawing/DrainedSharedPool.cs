using System.Buffers;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     Holds every array the shared pool keeps of the sizes a 200 × 200 draw takes, until disposed: the pool as another
///     thread drawing at the same time, or a collection that trimmed it, leaves it. A rent from it then allocates.
/// </summary>
/// <remarks>
///     The pool keeps one array of a size for each thread and a few for each core, and a rent looks in all of them; taking
///     more than all of them holds is what empties it. Renting allocates, so it is done before a measurement starts.
/// </remarks>
internal sealed class DrainedSharedPool : IDisposable
{
    private const int SmallestSize = 16;
    private const int LargestSize = 4096;

    private readonly List<float[]> _floats = [];
    private readonly List<int[]> _ints = [];
    private readonly List<EdgeLine[]> _lines = [];

    public DrainedSharedPool() => Again();

    /// <summary>Empties the pool again, of what a draw gave back to it since: held too, until disposed.</summary>
    public void Again()
    {
        // Several times the arrays the pool can hold for each size: one per thread and eight for each core.
        var each = Environment.ProcessorCount * 8 * 2 + 8;
        for (var size = SmallestSize; size <= LargestSize; size *= 2)
        {
            for (var i = 0; i < each; i++)
            {
                _floats.Add(ArrayPool<float>.Shared.Rent(size));
                _ints.Add(ArrayPool<int>.Shared.Rent(size));
                _lines.Add(ArrayPool<EdgeLine>.Shared.Rent(size));
            }
        }
    }

    public void Dispose()
    {
        foreach (var array in _floats)
            ArrayPool<float>.Shared.Return(array);
        foreach (var array in _ints)
            ArrayPool<int>.Shared.Return(array);
        foreach (var array in _lines)
            ArrayPool<EdgeLine>.Shared.Return(array);
    }
}
