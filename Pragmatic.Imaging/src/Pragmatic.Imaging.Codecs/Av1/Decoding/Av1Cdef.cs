// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The constrained directional enhancement filter at 8 bits, libaom's <c>cdef.c</c>, over the kernel of
///     <c>cdef_block.c</c> (<see cref="Av1CdefKernel" />). Each 64x64 unit with a strength filters its 8x8 blocks that code
///     coefficients, along the direction the luma block shows. Every block reads the deblocked frame, never a neighbour
///     CDEF has already changed; past the decoded area a sample counts as <see cref="Av1CdefKernel.VeryLarge" />, which the
///     filter ignores.
/// </summary>
internal sealed class Av1Cdef
{
    private const int Border = Av1CdefKernel.Border;
    private const int WindowStride = Av1CdefKernel.WindowStride;

    private static readonly int[] Convert422 = [7, 0, 2, 4, 5, 6, 6, 6];
    private static readonly int[] Convert440 = [1, 2, 2, 2, 3, 4, 6, 0];

    private readonly Av1FrameHeader _frame;
    private readonly Av1ModeInfo?[] _grid;
    private readonly int _ssx;
    private readonly int _ssy;
    private readonly byte[][] _source;
    private readonly int[] _direction = new int[64];
    private readonly int[] _variance = new int[64];
    private readonly short[] _window = new short[Av1CdefKernel.WindowLength];

    private Av1Cdef(Av1Frame source, Av1SequenceHeader sequence, Av1FrameHeader frame, Av1ModeInfo?[] grid)
    {
        _frame = frame;
        _grid = grid;
        _ssx = sequence.SubsamplingX;
        _ssy = sequence.SubsamplingY;
        _source = source.Samples;
    }

    /// <summary>
    ///     Filters <paramref name="picture" /> in place, as <c>av1_cdef_frame</c> does. <paramref name="deblocked" />, when
    ///     given, is a copy of the picture as it is now, which CDEF reads instead of making one.
    /// </summary>
    public static void Apply(Av1Frame picture, Av1Frame? deblocked, Av1SequenceHeader sequence, Av1FrameHeader frame,
        Av1ModeInfo?[] grid)
    {
        if (frame.CodedLossless || frame.AllowIntrabc || !sequence.EnableCdef
            || (frame.CdefBits == 0 && frame.CdefStrengths[0] == 0 && frame.CdefUvStrengths[0] == 0))
            return;
        var source = deblocked ?? picture.Clone();
        var cdef = new Av1Cdef(source, sequence, frame, grid);
        var unitRows = (frame.MiRows + 15) / 16;
        var unitCols = (frame.MiCols + 15) / 16;
        for (var row = 0; row < unitRows; row++)
        for (var col = 0; col < unitCols; col++)
            cdef.FilterUnit(picture, row, col);
        if (deblocked is null)
            source.Release();
    }

    /// <summary><c>cdef_fb_col</c>: one 64x64 unit, every plane.</summary>
    private void FilterUnit(Av1Frame picture, int unitRow, int unitCol)
    {
        var mi = _grid[(unitRow * 16 * _frame.MiCols) + (unitCol * 16)];
        if (mi is null || mi.CdefStrength == -1)
            return;
        int luma = _frame.CdefStrengths[mi.CdefStrength], chroma = _frame.CdefUvStrengths[mi.CdefStrength];
        Span<int> level = [luma / 4, chroma / 4];
        Span<int> secondary = [luma % 4, chroma % 4];
        for (var type = 0; type < 2; type++)
            secondary[type] += secondary[type] == 3 ? 1 : 0;
        var lumaZero = level[0] == 0 && secondary[0] == 0;
        var chromaZero = picture.Planes == 1 || (level[1] == 0 && secondary[1] == 0);
        if (lumaZero && chromaZero)
            return;

        Span<int> blocks = stackalloc int[64];
        var count = SkippedBlocks(unitRow * 16, unitCol * 16, blocks);
        if (count == 0)
            return;
        blocks = blocks[..count];
        for (var plane = 0; plane < picture.Planes; plane++)
        {
            // Luma is filtered even at zero strength, since the chroma planes take its directions.
            if (plane != 0 && chromaZero)
                continue;
            var type = plane == 0 ? 0 : 1;
            FilterPlane(picture, plane, unitRow, unitCol, blocks, level[type], secondary[type]);
        }
    }

    /// <summary><c>av1_cdef_compute_sb_list</c>: the 8x8 blocks of the unit with coefficients, each as row * 8 + column.</summary>
    private int SkippedBlocks(int miRow, int miCol, Span<int> blocks)
    {
        var rows = Math.Min(_frame.MiRows - miRow, 16);
        var cols = Math.Min(_frame.MiCols - miCol, 16);
        var count = 0;
        for (var r = 0; r < rows; r += 2)
        for (var c = 0; c < cols; c += 2)
        {
            var skipped = true;
            for (var y = 0; y < 2 && skipped; y++)
            for (var x = 0; x < 2 && skipped; x++)
                skipped = _grid[((miRow + r + y) * _frame.MiCols) + miCol + c + x]!.Skip;
            if (!skipped)
                blocks[count++] = ((r >> 1) * 8) + (c >> 1);
        }

        return count;
    }

    /// <summary><c>av1_cdef_filter_fb</c>: one plane of a unit.</summary>
    private void FilterPlane(Av1Frame picture, int plane, int unitRow, int unitCol, ReadOnlySpan<int> blocks, int level, int secondary)
    {
        var xdec = plane == 0 ? 0 : _ssx;
        var ydec = plane == 0 ? 0 : _ssy;
        var damping = _frame.CdefDamping - (plane != 0 ? 1 : 0);
        var blockWidth = 8 >> xdec;
        var blockHeight = 8 >> ydec;
        var originX = (unitCol * 64) >> xdec;
        var originY = (unitRow * 64) >> ydec;
        var limitX = (_frame.MiCols * 4) >> xdec;
        var limitY = (_frame.MiRows * 4) >> ydec;
        var source = _source[plane];
        var stride = picture.Stride[plane];

        if (plane == 0)
        {
            foreach (var block in blocks)
                _direction[block] = Av1CdefKernel.FindDirection(source, stride, originY + ((block >> 3) * 8), originX + ((block & 7) * 8),
                    out _variance[block]);
        }
        else if (plane == 1 && xdec != ydec)
        {
            foreach (var block in blocks)
                _direction[block] = (xdec != 0 ? Convert422 : Convert440)[_direction[block]];
        }

        Av1CdefKernel.FillWindow(_window, source, stride, originX, originY, 64 >> xdec, 64 >> ydec, limitX, limitY);
        var kernel = new Av1CdefKernel(_window, damping, secondary);
        var destination = picture.Samples[plane];
        foreach (var block in blocks)
        {
            var strength = plane != 0 ? level : Av1CdefKernel.AdjustStrength(level, _variance[block]);
            var row = (block >> 3) * blockHeight;
            var column = (block & 7) * blockWidth;
            kernel.FilterBlock(destination.AsSpan(((originY + row) * stride) + originX + column), stride,
                ((row + Border) * WindowStride) + column + Border, blockWidth, blockHeight, strength, level != 0 ? _direction[block] : 0);
        }
    }
}
