namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     A tag tree (T.800 B.10.2): a value per leaf of a <c>width</c> x <c>height</c> grid, coded so that a node holds
///     the least value below it. Decoding against a threshold reads only the bits that tell whether a leaf's value is
///     below it, and remembers what was learned for the next threshold.
/// </summary>
internal sealed class Jpeg2000TagTree
{
    // Every node, the leaves first and the root last; parent[i] is -1 at the root.
    private readonly int[] _parent;
    private readonly int[] _value;
    private readonly int[] _lower;
    private readonly int _width;

    public Jpeg2000TagTree(int width, int height)
    {
        _width = width;
        var levels = new List<(int Width, int Height)>();
        int w = width, h = height;
        do
        {
            levels.Add((w, h));
            w = (w + 1) / 2;
            h = (h + 1) / 2;
        }
        while (levels[^1].Width * levels[^1].Height > 1);

        var total = levels.Sum(l => l.Width * l.Height);
        _parent = new int[total];
        _value = new int[total];
        _lower = new int[total];
        Array.Fill(_value, int.MaxValue);

        var start = 0;
        for (var level = 0; level < levels.Count; level++)
        {
            var (lw, lh) = levels[level];
            var parentStart = start + lw * lh;
            for (var y = 0; y < lh; y++)
            {
                for (var x = 0; x < lw; x++)
                {
                    _parent[start + y * lw + x] = level + 1 < levels.Count ? parentStart + y / 2 * levels[level + 1].Width + x / 2 : -1;
                }
            }

            start = parentStart;
        }
    }

    /// <summary>
    ///     Whether the leaf at (<paramref name="x" />, <paramref name="y" />) has a value below <paramref name="threshold" />,
    ///     reading from <paramref name="bits" /> only what that takes.
    /// </summary>
    public bool IsBelow(Jpeg2000PacketBitReader bits, int x, int y, int threshold) => Decode(bits, x, y, threshold) < threshold;

    /// <summary>The value of the leaf at (<paramref name="x" />, <paramref name="y" />), read in full.</summary>
    public int Value(Jpeg2000PacketBitReader bits, int x, int y)
    {
        // Each threshold raises the bound by one; the value is found when it falls below the threshold.
        var threshold = 1;
        while (Decode(bits, x, y, threshold) >= threshold)
        {
            threshold++;
            if (threshold > 64)
                throw new ImageDecodeException("JPEG 2000: a tag tree holds a value past what a packet header can mean.");
        }

        return _value[y * _width + x];
    }

    private int Decode(Jpeg2000PacketBitReader bits, int x, int y, int threshold)
    {
        Span<int> path = stackalloc int[40];
        var depth = 0;
        for (var node = y * _width + x; node >= 0; node = _parent[node])
            path[depth++] = node;

        var low = 0;
        for (var i = depth - 1; i >= 0; i--)
        {
            var node = path[i];
            if (low > _lower[node])
                _lower[node] = low;
            else
                low = _lower[node];

            while (low < threshold && low < _value[node])
            {
                if (bits.ReadBit() == 1)
                    _value[node] = low;
                else
                    low++;
            }

            _lower[node] = low;
        }

        return _value[path[0]];
    }
}
