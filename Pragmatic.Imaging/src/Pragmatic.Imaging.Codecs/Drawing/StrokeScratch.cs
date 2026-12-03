using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     What a stroke works in, kept for the next stroke on the same thread so that a stroke allocates none of it: the
///     polylines of the path and of its dashes, the points the dasher and the stroker collect, the dash pattern. Taken with
///     <see cref="Rent" /> and given back with <see cref="Return" />; one taken while another is out is a new one.
/// </summary>
internal sealed class StrokeScratch
{
    // A list grown past this many points by one large path is let go when it comes back, so a thread does not hold it.
    private const int MostKept = 1 << 16;

    [ThreadStatic]
    private static StrokeScratch? t_spare;

    private float[] _pattern = new float[8];

    private StrokeScratch()
    {
    }

    public PolylineSet Lines { get; } = new();

    public PolylineSet Dashes { get; } = new();

    public List<Vector2> Piece { get; } = [];

    public List<Vector2> First { get; } = [];

    public List<Vector2> Kept { get; } = [];

    public List<Vector2> Left { get; } = [];

    public List<Vector2> Right { get; } = [];

    public static StrokeScratch Rent()
    {
        var scratch = t_spare ?? new StrokeScratch();
        t_spare = null;
        return scratch;
    }

    /// <summary>Room for a dash pattern of <paramref name="length" /> lengths.</summary>
    public Span<float> Pattern(int length)
    {
        if (_pattern.Length < length)
            _pattern = new float[length];
        return _pattern.AsSpan(0, length);
    }

    public void Return()
    {
        Lines.Clear(MostKept);
        Dashes.Clear(MostKept);
        foreach (var list in (ReadOnlySpan<List<Vector2>>)[Piece, First, Kept, Left, Right])
        {
            list.Clear();
            if (list.Capacity > MostKept)
                list.Capacity = 0;
        }

        t_spare = this;
    }
}
