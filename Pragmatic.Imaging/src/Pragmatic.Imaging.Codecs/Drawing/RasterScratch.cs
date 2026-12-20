namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     What <see cref="CoverageRasterizer" /> works in, kept for the next fill on the same thread: the lines in row order, the
///     active list, the row's accumulation and coverage, the count of lines by row. Taken with <see cref="Rent" /> and given
///     back with <see cref="Return" />; one taken while another is out is a new one.
/// </summary>
/// <remarks>
///     These came from the shared array pool, which is not this thread's: another thread drawing at the same time takes from
///     it, and a collection under memory pressure trims it, so a fill that found it empty allocated (#1182).
/// </remarks>
internal sealed class RasterScratch
{
    [ThreadStatic]
    private static RasterScratch? t_spare;

    private RasterScratch()
    {
    }

    public EdgeLine[] Sorted { get; private set; } = [];

    public int[] Active { get; private set; } = [];

    public float[] Accumulation { get; private set; } = [];

    public float[] Coverage { get; private set; } = [];

    public int[] Starts { get; private set; } = [];

    /// <summary>Room for a fill of <paramref name="lines" /> lines over an area <paramref name="width" /> wide and <paramref name="height" /> high.</summary>
    public static RasterScratch Rent(int lines, int width, int height)
    {
        var scratch = t_spare ?? new RasterScratch();
        t_spare = null;
        scratch.Sorted = KeptArrays.AtLeast(scratch.Sorted, lines);
        scratch.Active = KeptArrays.AtLeast(scratch.Active, lines);
        scratch.Accumulation = KeptArrays.AtLeast(scratch.Accumulation, width + 2);
        scratch.Coverage = KeptArrays.AtLeast(scratch.Coverage, width);
        scratch.Starts = KeptArrays.AtLeast(scratch.Starts, height + 1);
        return scratch;
    }

    public void Return()
    {
        Sorted = KeptArrays.Keepable(Sorted);
        Active = KeptArrays.Keepable(Active);
        Accumulation = KeptArrays.Keepable(Accumulation);
        Coverage = KeptArrays.Keepable(Coverage);
        Starts = KeptArrays.Keepable(Starts);
        t_spare = this;
    }
}
