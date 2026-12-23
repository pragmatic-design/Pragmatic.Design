namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The loop filter of AV1 (7.14) as a decoder runs it on a key frame of this encoder: one level for every edge, no
///     sharpness, no deltas; every transform edge of every intra block is filtered, the vertical ones of a plane first,
///     then the horizontal ones. Intra prediction reads the samples before it, so it runs once the tile is coded, in
///     bands (<see cref="Av1DeblockJob" />).
/// </summary>
internal static class Av1Deblocker
{
    /// <summary>
    ///     The level for <paramref name="baseQIndex" />: libaom's choice when it picks the level from the quantizer
    ///     (<c>LPF_PICK_FROM_Q</c>, 8-bit, key frame).
    /// </summary>
    public static int LevelFor(int baseQIndex) =>
        Math.Clamp(((Av1Quantizer.AcStep(baseQIndex) * 20723) + 1015158 + (1 << 17) >> 18) - 4, 0, 63);

    /// <summary>
    ///     <c>edge_loop_filter()</c> over one band of <paramref name="plane" /> of <paramref name="planes" /> at
    ///     <paramref name="level" />: for the
    ///     vertical edges (<paramref name="pass" /> 0) the 4×4 rows <paramref name="from" /> to <paramref name="to" />,
    ///     for the horizontal ones those columns, top to bottom. A vertical edge's filter moves samples along its row only,
    ///     a horizontal one's along its column only, so the bands of a pass are independent. Per 8×8 block row-major,
    ///     <paramref name="sizes" /> holds the transform width of the block covering it in 4×4 units as a power of two:
    ///     for luma its luma transform's (0 for 4×4), for chroma its size code (0 for 8×8 to 2 for 32×32).
    /// </summary>
    public static void FilterBand(Av1Planes planes, ReadOnlySpan<byte> sizes, int level, int plane, int pass, int from, int to)
    {
        var sub = plane == 0 ? 0 : 1;
        var samples = plane == 0 ? planes.Y : plane == 1 ? planes.U : planes.V;
        var stride = plane == 0 ? planes.LumaWidth : planes.ChromaWidth;
        var miCols = planes.LumaWidth >> 2;
        var miRows = planes.LumaHeight >> 2;
        var blockCols = planes.LumaWidth >> 3;
        var limit = Math.Max(1, level);
        var blimit = (2 * (level + 2)) + limit;
        var thresh = level >> 4;
        var step = 1 << sub;
        var rowTo = pass == 0 ? Math.Min(to, miRows) : miRows;
        var colTo = pass == 1 ? Math.Min(to, miCols) : miCols;
        for (var row = pass == 0 ? from : 0; row < rowTo; row += step)
        {
            for (var col = pass == 1 ? from : 0; col < colTo; col += step)
            {
                var x = col << 2;
                var y = row << 2;
                if (x >= planes.Width || y >= planes.Height || (pass == 0 && x == 0) || (pass == 1 && y == 0))
                    continue;
                var xP = x >> sub;
                var yP = y >> sub;
                var txSize = TransformWidth(sizes, blockCols, row, col);
                if ((pass == 0 ? xP : yP) % txSize != 0)
                    continue;
                var previous = pass == 0
                    ? TransformWidth(sizes, blockCols, row, col - step)
                    : TransformWidth(sizes, blockCols, row - step, col);
                var filterSize = Math.Min(plane == 0 ? 16 : 8, Math.Min(txSize, previous));
                var along = pass == 0 ? stride : 1;
                var across = pass == 0 ? 1 : stride;
                var at = (yP * stride) + xP;
                for (var i = 0; i < 4; i++)
                    Sample(samples, at + (i * along), across, plane, filterSize, limit, blimit, thresh);
            }
        }
    }

    private static int TransformWidth(ReadOnlySpan<byte> sizes, int blockCols, int row, int col) =>
        4 << sizes[((row >> 1) * blockCols) + (col >> 1)];

    // sample_filtering() across the edge between at - across and at: the masks, then the narrow or a wide filter.
    private static void Sample(byte[] s, int at, int d, int plane, int filterSize, int limit, int blimit, int thresh)
    {
        int Q(int k) => s[at + (k * d)];
        int P(int k) => s[at - ((k + 1) * d)];

        var filterLength = filterSize == 4 ? 4 : plane != 0 ? 6 : filterSize == 8 ? 8 : 16;
        var p0 = P(0);
        var p1 = P(1);
        var q0 = Q(0);
        var q1 = Q(1);
        var hev = Math.Abs(p1 - p0) > thresh || Math.Abs(q1 - q0) > thresh;
        var mask = (Math.Abs(p0 - q0) * 2) + (Math.Abs(p1 - q1) / 2) > blimit
            || Math.Abs(p1 - p0) > limit || Math.Abs(q1 - q0) > limit;
        var flat = false;
        if (filterLength >= 6)
        {
            var p2 = P(2);
            var q2 = Q(2);
            mask |= Math.Abs(p2 - p1) > limit || Math.Abs(q2 - q1) > limit;
            flat = Math.Abs(p1 - p0) <= 1 && Math.Abs(q1 - q0) <= 1 && Math.Abs(p2 - p0) <= 1 && Math.Abs(q2 - q0) <= 1;
            if (filterLength >= 8)
            {
                var p3 = P(3);
                var q3 = Q(3);
                mask |= Math.Abs(p3 - p2) > limit || Math.Abs(q3 - q2) > limit;
                flat &= Math.Abs(p3 - p0) <= 1 && Math.Abs(q3 - q0) <= 1;
            }
        }

        if (mask)
            return;
        if (filterSize == 4 || !flat)
        {
            Narrow(s, at, d, hev, p1, p0, q0, q1);
            return;
        }

        var flat2 = filterSize == 16
            && Math.Abs(P(6) - p0) <= 1 && Math.Abs(Q(6) - q0) <= 1
            && Math.Abs(P(5) - p0) <= 1 && Math.Abs(Q(5) - q0) <= 1
            && Math.Abs(P(4) - p0) <= 1 && Math.Abs(Q(4) - q0) <= 1;
        Wide(s, at, d, plane, flat2 ? 4 : 3);
    }

    // narrow_filter(): at most two samples on each side, signed around 128.
    private static void Narrow(byte[] s, int at, int d, bool hev, int p1, int p0, int q0, int q1)
    {
        var ps1 = p1 - 128;
        var ps0 = p0 - 128;
        var qs0 = q0 - 128;
        var qs1 = q1 - 128;
        var filter = hev ? Clamp4(ps1 - qs1) : 0;
        filter = Clamp4(filter + (3 * (qs0 - ps0)));
        var filter1 = Clamp4(filter + 4) >> 3;
        var filter2 = Clamp4(filter + 3) >> 3;
        s[at] = (byte)(Clamp4(qs0 - filter1) + 128);
        s[at - d] = (byte)(Clamp4(ps0 + filter2) + 128);
        if (hev)
            return;
        filter = (filter1 + 1) >> 1;
        s[at + d] = (byte)(Clamp4(qs1 - filter) + 128);
        s[at - (2 * d)] = (byte)(Clamp4(ps1 + filter) + 128);
    }

    private static int Clamp4(int value) => Math.Clamp(value, -128, 127);

    // wide_filter(): a low-pass over 2n + 1 taps, the centre ones doubled, replacing n samples on each side.
    private static void Wide(byte[] s, int at, int d, int plane, int log2Size)
    {
        var n = log2Size == 4 ? 6 : plane == 0 ? 3 : 2;
        var n2 = log2Size == 3 && plane == 0 ? 0 : 1;
        Span<int> taps = stackalloc int[14];
        for (var k = -(n + 1); k <= n; k++)
            taps[k + 7] = s[at + (k * d)];
        Span<int> filtered = stackalloc int[12];
        for (var i = -n; i < n; i++)
        {
            var t = 0;
            for (var j = -n; j <= n; j++)
            {
                var p = Math.Clamp(i + j, -(n + 1), n);
                t += taps[p + 7] * (Math.Abs(j) <= n2 ? 2 : 1);
            }

            filtered[i + 6] = (t + (1 << (log2Size - 1))) >> log2Size;
        }

        for (var i = -n; i < n; i++)
            s[at + (i * d)] = (byte)filtered[i + 6];
    }
}
