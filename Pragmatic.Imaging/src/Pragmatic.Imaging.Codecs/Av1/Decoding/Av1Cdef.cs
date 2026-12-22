// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The constrained directional enhancement filter at 8 bits, libaom's <c>cdef.c</c> and <c>cdef_block.c</c>. Each 64x64
///     unit with a strength filters its 8x8 blocks that code coefficients, along the direction the luma block shows. Every
///     block reads the deblocked frame, never a neighbour CDEF has already changed; past the decoded area a sample counts
///     as <see cref="VeryLarge" />, which the filter ignores.
/// </summary>
internal sealed class Av1Cdef
{
    /// <summary><c>CDEF_VERY_LARGE</c>.</summary>
    private const int VeryLarge = 30000;

    /// <summary>The farthest a tap reaches, in rows or columns.</summary>
    private const int Border = 2;

    private const int WindowStride = 64 + 2 * Border;

    /// <summary><c>cdef_directions</c> as (row, column) steps, the two taps of each of the 8 directions.</summary>
    private static readonly int[] DirectionRows = [-1, -2, 0, -1, 0, 0, 0, 1, 1, 2, 1, 2, 1, 2, 1, 2];

    private static readonly int[] DirectionCols = [1, 2, 1, 2, 1, 2, 1, 2, 1, 2, 0, 1, 0, 0, 0, -1];

    private static readonly int[] DivTable = [0, 840, 420, 280, 210, 168, 140, 120, 105];
    private static readonly int[] Convert422 = [7, 0, 2, 4, 5, 6, 6, 6];
    private static readonly int[] Convert440 = [1, 2, 2, 2, 3, 4, 6, 0];

    private readonly Av1FrameHeader _frame;
    private readonly Av1ModeInfo?[] _grid;
    private readonly int _ssx;
    private readonly int _ssy;
    private readonly byte[][] _source;
    private readonly int[] _direction = new int[64];
    private readonly int[] _variance = new int[64];
    private readonly int[] _window = new int[WindowStride * WindowStride];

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
        var mi = _grid[unitRow * 16 * _frame.MiCols + unitCol * 16];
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
                skipped = _grid[(miRow + r + y) * _frame.MiCols + miCol + c + x]!.Skip;
            if (!skipped)
                blocks[count++] = (r >> 1) * 8 + (c >> 1);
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
        var originX = unitCol * 64 >> xdec;
        var originY = unitRow * 64 >> ydec;
        var limitX = _frame.MiCols * 4 >> xdec;
        var limitY = _frame.MiRows * 4 >> ydec;
        var source = _source[plane];
        var stride = picture.Stride[plane];

        if (plane == 0)
        {
            foreach (var block in blocks)
                _direction[block] = FindDirection(source, stride, originY + (block >> 3) * 8, originX + (block & 7) * 8,
                    out _variance[block]);
        }
        else if (plane == 1 && xdec != ydec)
        {
            foreach (var block in blocks)
                _direction[block] = (xdec != 0 ? Convert422 : Convert440)[_direction[block]];
        }

        FillWindow(source, stride, originX, originY, 64 >> xdec, 64 >> ydec, limitX, limitY);
        var plan = new Plan(_window, damping, secondary);
        var destination = picture.Samples[plane];
        foreach (var block in blocks)
        {
            var strength = plane != 0 ? level : AdjustStrength(level, _variance[block]);
            var row = (block >> 3) * blockHeight;
            var column = (block & 7) * blockWidth;
            plan.FilterBlock(destination.AsSpan((originY + row) * stride + originX + column), stride, (row + Border) * WindowStride + column + Border,
                blockWidth, blockHeight, strength, level != 0 ? _direction[block] : 0);
        }
    }

    /// <summary>
    ///     The unit's samples with <see cref="Border" /> around them, as libaom's <c>cdef_prepare_fb</c> lays them out: what
    ///     lies past the decoded area is <see cref="VeryLarge" />, so the filter reads every tap without a bounds check.
    /// </summary>
    private void FillWindow(byte[] source, int stride, int originX, int originY, int width, int height, int limitX, int limitY)
    {
        var window = _window.AsSpan();
        for (var r = 0; r < height + 2 * Border; r++)
        {
            var y = originY - Border + r;
            var line = window.Slice(r * WindowStride, width + 2 * Border);
            if (y < 0 || y >= limitY)
            {
                line.Fill(VeryLarge);
                continue;
            }

            var first = originX - Border;
            var from = Math.Max(first, 0);
            var to = Math.Min(originX + width + Border, limitX);
            line[..(from - first)].Fill(VeryLarge);
            var samples = source.AsSpan(y * stride + from, Math.Max(to - from, 0));
            for (var x = 0; x < samples.Length; x++)
                line[from - first + x] = samples[x];
            line[(from - first + samples.Length)..].Fill(VeryLarge);
        }
    }

    /// <summary><c>adjust_strength</c>: a strongly directional block is filtered harder.</summary>
    private static int AdjustStrength(int strength, int variance)
    {
        var i = variance >> 6 != 0 ? Math.Min(31 - int.LeadingZeroCount(variance >> 6), 12) : 0;
        return variance != 0 ? (strength * (4 + i) + 8) >> 4 : 0;
    }

    /// <summary><c>cdef_find_dir_c</c> at 8 bits: the direction of an 8x8 luma block, and how strongly it shows.</summary>
    private static int FindDirection(byte[] samples, int stride, int top, int left, out int variance)
    {
        Span<int> cost = stackalloc int[8];
        Span<int> partial = stackalloc int[8 * 15];
        partial.Clear();
        for (var i = 0; i < 8; i++)
        for (var j = 0; j < 8; j++)
        {
            var x = samples[(top + i) * stride + left + j] - 128;
            partial[0 * 15 + i + j] += x;
            partial[1 * 15 + i + j / 2] += x;
            partial[2 * 15 + i] += x;
            partial[3 * 15 + 3 + i - j / 2] += x;
            partial[4 * 15 + 7 + i - j] += x;
            partial[5 * 15 + 3 - i / 2 + j] += x;
            partial[6 * 15 + j] += x;
            partial[7 * 15 + i / 2 + j] += x;
        }

        cost.Clear();
        for (var i = 0; i < 8; i++)
        {
            cost[2] += partial[2 * 15 + i] * partial[2 * 15 + i];
            cost[6] += partial[6 * 15 + i] * partial[6 * 15 + i];
        }

        cost[2] *= DivTable[8];
        cost[6] *= DivTable[8];
        for (var i = 0; i < 7; i++)
        {
            cost[0] += (partial[i] * partial[i] + partial[14 - i] * partial[14 - i]) * DivTable[i + 1];
            cost[4] += (partial[4 * 15 + i] * partial[4 * 15 + i] + partial[4 * 15 + 14 - i] * partial[4 * 15 + 14 - i])
                       * DivTable[i + 1];
        }

        cost[0] += partial[7] * partial[7] * DivTable[8];
        cost[4] += partial[4 * 15 + 7] * partial[4 * 15 + 7] * DivTable[8];
        for (var i = 1; i < 8; i += 2)
        {
            for (var j = 0; j < 5; j++)
                cost[i] += partial[i * 15 + 3 + j] * partial[i * 15 + 3 + j];
            cost[i] *= DivTable[8];
            for (var j = 0; j < 3; j++)
                cost[i] += (partial[i * 15 + j] * partial[i * 15 + j] + partial[i * 15 + 10 - j] * partial[i * 15 + 10 - j])
                           * DivTable[2 * j + 2];
        }

        var bestCost = 0;
        var best = 0;
        for (var i = 0; i < 8; i++)
        {
            if (cost[i] <= bestCost)
                continue;
            bestCost = cost[i];
            best = i;
        }

        variance = (bestCost - cost[(best + 4) & 7]) >> 10;
        return best;
    }

    /// <summary>What every block of one plane of a unit shares: the window it reads, and the strengths that do not vary.</summary>
    private readonly struct Plan(int[] window, int damping, int secondary)
    {
        /// <summary>
        ///     <c>cdef_filter_block_internal</c> on the block whose first sample is at <paramref name="at" /> in the window,
        ///     written to <paramref name="destination" />.
        /// </summary>
        public void FilterBlock(Span<byte> destination, int destinationStride, int at, int width, int height, int primary, int direction)
        {
            var enablePrimary = primary != 0;
            var enableSecondary = secondary != 0;
            var clip = enablePrimary && enableSecondary;
            var primaryTap0 = (primary & 1) == 0 ? 4 : 3;
            var primaryTap1 = (primary & 1) == 0 ? 2 : 3;
            var primaryShift = Shift(primary);
            var secondaryShift = Shift(secondary);
            int p0 = Offset(direction, 0), p1 = Offset(direction, 1);
            int a0 = Offset((direction + 2) & 7, 0), a1 = Offset((direction + 2) & 7, 1);
            int b0 = Offset((direction + 6) & 7, 0), b1 = Offset((direction + 6) & 7, 1);
            var samples = window.AsSpan();
            for (var i = 0; i < height; i++)
            for (var j = 0; j < width; j++)
            {
                var k = at + i * WindowStride + j;
                var center = samples[k];
                var sum = 0;
                int max = center, min = center;
                if (enablePrimary)
                {
                    int x0 = samples[k + p0], x1 = samples[k - p0], x2 = samples[k + p1], x3 = samples[k - p1];
                    sum += primaryTap0 * (Constrain(x0 - center, primary, primaryShift) + Constrain(x1 - center, primary, primaryShift));
                    sum += primaryTap1 * (Constrain(x2 - center, primary, primaryShift) + Constrain(x3 - center, primary, primaryShift));
                    if (clip)
                    {
                        Extend(x0, x1, ref min, ref max);
                        Extend(x2, x3, ref min, ref max);
                    }
                }

                if (enableSecondary)
                {
                    int s0 = samples[k + a0], s1 = samples[k - a0], s2 = samples[k + b0], s3 = samples[k - b0];
                    int t0 = samples[k + a1], t1 = samples[k - a1], t2 = samples[k + b1], t3 = samples[k - b1];
                    if (clip)
                    {
                        Extend(s0, s1, ref min, ref max);
                        Extend(s2, s3, ref min, ref max);
                        Extend(t0, t1, ref min, ref max);
                        Extend(t2, t3, ref min, ref max);
                    }

                    sum += 2 * (Constrain(s0 - center, secondary, secondaryShift) + Constrain(s1 - center, secondary, secondaryShift)
                                + Constrain(s2 - center, secondary, secondaryShift) + Constrain(s3 - center, secondary, secondaryShift));
                    sum += Constrain(t0 - center, secondary, secondaryShift) + Constrain(t1 - center, secondary, secondaryShift)
                           + Constrain(t2 - center, secondary, secondaryShift) + Constrain(t3 - center, secondary, secondaryShift);
                }

                var value = center + ((8 + sum - (sum < 0 ? 1 : 0)) >> 4);
                if (clip)
                    value = Math.Clamp(value, min, max);
                destination[i * destinationStride + j] = (byte)value;
            }
        }

        /// <summary>The window offset of the <paramref name="k" />th tap of a direction.</summary>
        private static int Offset(int direction, int k) =>
            DirectionRows[direction * 2 + k] * WindowStride + DirectionCols[direction * 2 + k];

        /// <summary><c>constrain</c>'s shift for a strength: zero strength never reaches it.</summary>
        private int Shift(int threshold) =>
            threshold == 0 ? 0 : Math.Max(0, damping - (31 - int.LeadingZeroCount(threshold)));

        private static void Extend(int a, int b, ref int min, ref int max)
        {
            if (a != VeryLarge)
                max = Math.Max(a, max);
            if (b != VeryLarge)
                max = Math.Max(b, max);
            min = Math.Min(a, min);
            min = Math.Min(b, min);
        }

        /// <summary><c>constrain</c>, with its shift worked out once per block.</summary>
        private static int Constrain(int difference, int threshold, int shift)
        {
            var magnitude = Math.Abs(difference);
            var value = Math.Clamp(threshold - (magnitude >> shift), 0, magnitude);
            return difference < 0 ? -value : value;
        }
    }
}
