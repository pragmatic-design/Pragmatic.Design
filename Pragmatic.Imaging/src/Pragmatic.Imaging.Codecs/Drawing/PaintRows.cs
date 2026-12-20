namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     The rows a draw paints through, kept for the next draw on the same thread: the paint's colours and the pixels below
///     them, four floats a pixel, and, for text, a glyph's coverage. Taken with <see cref="Rent" /> and given back with
///     <see cref="Return" />; one taken while another is out is a new one.
/// </summary>
/// <remarks>
///     These came from the shared array pool, which another thread drawing at the same time takes from and a collection
///     under memory pressure trims, so a draw that found it empty allocated (#1182).
/// </remarks>
internal sealed class PaintRows
{
    [ThreadStatic]
    private static PaintRows? t_spare;

    private PaintRows()
    {
    }

    public float[] Below { get; private set; } = [];

    public float[] Above { get; private set; } = [];

    public float[] Coverage { get; private set; } = [];

    /// <summary>Rows for an image <paramref name="width" /> pixels wide.</summary>
    public static PaintRows Rent(int width)
    {
        var rows = t_spare ?? new PaintRows();
        t_spare = null;
        rows.Below = KeptArrays.AtLeast(rows.Below, width * 4);
        rows.Above = KeptArrays.AtLeast(rows.Above, width * 4);
        rows.Coverage = KeptArrays.AtLeast(rows.Coverage, width);
        return rows;
    }

    public void Return()
    {
        Below = KeptArrays.Keepable(Below);
        Above = KeptArrays.Keepable(Above);
        Coverage = KeptArrays.Keepable(Coverage);
        t_spare = this;
    }
}
