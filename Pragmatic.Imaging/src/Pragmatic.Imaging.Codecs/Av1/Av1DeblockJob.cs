namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The loop filter of a frame (<see cref="Av1Deblocker" />) on the workers of a <see cref="Av1ParallelRunner" />: the
///     vertical edges of every plane in bands of rows, then the horizontal ones in bands of columns. The planes are
///     independent, and within a pass so are the bands; the decoder's order, all vertical edges of a plane before its
///     horizontal ones, is kept by the two passes.
/// </summary>
internal sealed class Av1DeblockJob : IAv1ParallelJob
{
    // A band's 4×4 units: 64 luma samples, a superblock.
    private const int BandUnits = 16;

    private readonly Av1ParallelRunner _runner = new();
    private Av1Planes? _planes;
    private byte[] _sizes = [];
    private byte[] _txSizes = [];
    private int _level;
    private int _pass;
    private int _bands;

    /// <summary>
    ///     Filters <paramref name="planes" /> at <paramref name="level" />. Per 8×8 block row-major, <paramref name="sizes" />
    ///     holds the size code of the block covering it (0 for 8×8 to 2 for 32×32), which is its chroma transform's width
    ///     in 4×4 units as a power of two, and <paramref name="txSizes" /> the same for its luma transform (0 for 4×4).
    /// </summary>
    public void Filter(Av1Planes planes, byte[] sizes, byte[] txSizes, int level)
    {
        if (level == 0)
            return;
        _planes = planes;
        _sizes = sizes;
        _txSizes = txSizes;
        _level = level;
        var planeCount = planes.Monochrome ? 1 : 3;
        for (var pass = 0; pass < 2; pass++)
        {
            _pass = pass;
            var units = pass == 0 ? planes.LumaHeight >> 2 : planes.LumaWidth >> 2;
            _bands = (units + BandUnits - 1) / BandUnits;
            _runner.Run(this, planeCount * _bands);
        }

        _planes = null;
        _sizes = [];
        _txSizes = [];
    }

    void IAv1ParallelJob.Run(int worker, int item)
    {
        var plane = item / _bands;
        var from = (item % _bands) * BandUnits;
        Av1Deblocker.FilterBand(_planes!, plane == 0 ? _txSizes : _sizes, _level, plane, _pass, from, from + BandUnits);
    }
}
