namespace Pragmatic.Imaging.Codecs.Av1;

internal sealed partial class Av1TileEncoder
{
    // λ over the square of the base AC step: what one bit is worth in squared error. The forward transform is eight
    // times orthonormal, so a step in the pixel domain is an eighth of the quantizer's; about 0.09 times the square of
    // that step (H.264's mode decision uses 0.136) codes the reference photographs smallest at the native encoder's SSIM.
    internal const double LambdaScale = 0.0014;

    // Per square width as log2 of its 4×4 units (2 for 16×16, 3 for 32×32): the state before the square was tried
    // whole, and the state coding it whole left.
    private readonly Av1BlockState[] _before = [new(), new(), new(), new()];
    private readonly Av1BlockState[] _whole = [new(), new(), new(), new()];
    private readonly Av1BlockState _superblock = new();

    // Per square width, as above: the state before a mode was tried, and the state of the cheapest mode so far.
    private readonly Av1BlockState[] _modeBefore = [new(), new(), new(), new()];
    private readonly Av1BlockState[] _modeBest = [new(), new(), new(), new()];

    // The luma modes tried with every transform: past seven, the cheaper SAD ranks rarely win once coded.
    private const int ModesTried = 7;

    // Leaves the square at 4×4 row r and column c, 4 << log2 samples wide, coded as the cheapest of whole and split by
    // squared error plus λ times the bits, and returns that cost. A 64×64 square is always split, as is a square that
    // crosses the frame's edge; an 8×8 one is always whole.
    private double Search(int r, int c, int log2)
    {
        if (r >= _miRows || c >= _miCols)
            return 0;
        if (log2 == 1)
            return Whole(r, c, 8, Av1RateCounter.Of(PartitionNone, _cdfs.PartitionW8(PartitionContext(r, c, log2))));

        var half = 1 << (log2 - 1);
        var inside = r + (2 * half) <= _miRows && c + (2 * half) <= _miCols;
        if (log2 == 4 || !inside)
            return Split(r, c, log2, half, inside ? SplitRate(r, c, log2) : 0);

        var partition = _cdfs.Partition(log2 - 2, PartitionContext(r, c, log2));
        var n = 4 << log2;
        Save(_before[log2], r, c, n);
        var whole = Whole(r, c, n, Av1RateCounter.Of(PartitionNone, partition));
        Save(_whole[log2], r, c, n);
        Restore(_before[log2], r, c, n);
        var split = Split(r, c, log2, half, Av1RateCounter.Of(PartitionSplit, partition));
        if (split <= whole)
            return split;
        Restore(_whole[log2], r, c, n);
        return whole;
    }

    private int SplitRate(int r, int c, int log2) =>
        Av1RateCounter.Of(PartitionSplit, _cdfs.Partition(log2 - 2, PartitionContext(r, c, log2)));

    private double Split(int r, int c, int log2, int half, int partitionRate) =>
        (_lambda * partitionRate / Av1RateCounter.OneBit)
        + Search(r, c, log2 - 1)
        + Search(r, c + half, log2 - 1)
        + Search(r + half, c, log2 - 1)
        + Search(r + half, c + half, log2 - 1);

    // The n-square at (r, c) coded whole: each of the modes nearest the source by SAD with the DCT, then the cheapest of
    // them with the other transform types of its size, then that mode with its transform halved once and twice (as far
    // as 4×4), in its type and in the DCT, and last the cheapest so far with its chroma predicted from its luma; keeping
    // whichever costs least once coded.
    private double Whole(int r, int c, int n, int partitionRate)
    {
        var log2 = System.Numerics.BitOperations.Log2((uint)n) - 2;
        Span<byte> modes = stackalloc byte[ModesTried];
        RankModes(c << 2, r << 2, n, HasAbove(r), HasLeft(c), modes);

        // Chroma reads only its own neighbours, which no luma try changes: its mode is chosen once for all of them, but
        // chroma from luma reads the luma, so it is tried once the luma is chosen.
        // A monochrome frame has no chroma to choose a mode for, and nothing to predict from luma.
        var uvPrediction = _monochrome ? Av1IntraPredictor.Dc : ChooseUvMode(c << 1, r << 1, n >> 1, HasAbove(r), HasLeft(c));
        ReadOnlySpan<byte> otherTypes = n < 32
            ? [Av1Transform.AdstAdst, Av1Transform.AdstDct, Av1Transform.DctAdst, Av1Transform.Idtx]
            : [];
        var whole = modes.Length + otherTypes.Length;
        var split = whole + (2 * (n == 8 ? 1 : 2));
        var tries = _monochrome ? split : split + 1;
        var best = double.MaxValue;
        var bestTry = 0;
        var bestMode = 0;
        var bestType = Av1Transform.DctDct;
        var bestTxN = n;
        var wholeMode = 0;
        var wholeType = Av1Transform.DctDct;
        Save(_modeBefore[log2], r, c, n);
        for (var i = 0; i < tries; i++)
        {
            int mode, txType, txN;
            var uv = uvPrediction;
            if (i < modes.Length)
                (mode, txType, txN) = (modes[i], Av1Transform.DctDct, n);
            else if (i < whole)
                (mode, txType, txN) = (bestMode, otherTypes[i - modes.Length], n);
            else if (i < split)
            {
                if (i == whole)
                    (wholeMode, wholeType) = (bestMode, bestType);
                var k = i - whole;
                txN = n >> (1 + (k >> 1));
                if ((k & 1) == 0)
                    (mode, txType) = (wholeMode, wholeType);
                else if (wholeType == Av1Transform.DctDct)
                    continue;
                else
                    (mode, txType) = (wholeMode, Av1Transform.DctDct);
            }
            else
                (mode, txType, txN, uv) = (bestMode, bestType, bestTxN, UvCfl);

            if (i > 0)
                Restore(_modeBefore[log2], r, c, n);
            var cost = Coded(r, c, n, mode, txType, uv, txN, partitionRate);
            if (cost >= best)
                continue;
            best = cost;
            bestTry = i;
            bestMode = mode;
            bestType = txType;
            bestTxN = txN;
            if (i < tries - 1)
                Save(_modeBest[log2], r, c, n);
        }

        if (bestTry < tries - 1)
            Restore(_modeBest[log2], r, c, n);
        return best;
    }

    private double Coded(int r, int c, int n, int mode, int txType, int uvPrediction, int txN, int partitionRate)
    {
        var rate = new Av1RateCounter { Cost = partitionRate };
        Block(ref rate, r, c, n, mode, txType, uvPrediction, txN);
        var x = c << 2;
        var y = r << 2;
        var distortion = SquaredError(_source.Y, _recon.Y, _source.LumaWidth, x, y, n);
        if (!_monochrome)
        {
            distortion += SquaredError(_source.U, _recon.U, _source.ChromaWidth, x >> 1, y >> 1, n >> 1)
                + SquaredError(_source.V, _recon.V, _source.ChromaWidth, x >> 1, y >> 1, n >> 1);
        }

        return distortion + (_lambda * rate.Cost / Av1RateCounter.OneBit);
    }

    private static long SquaredError(byte[] source, byte[] recon, int stride, int x, int y, int n)
    {
        long sum = 0;
        for (var row = 0; row < n; row++)
        {
            var at = ((y + row) * stride) + x;
            var from = source.AsSpan(at, n);
            var to = recon.AsSpan(at, n);
            for (var col = 0; col < n; col++)
            {
                var d = from[col] - to[col];
                sum += d * d;
            }
        }

        return sum;
    }

    // What coding the n-square at (r, c) changes: its reconstruction, its coefficient contexts and its block maps.
    private void Save(Av1BlockState state, int r, int c, int n)
    {
        CopyRegion(_recon.Y, _source.LumaWidth, c << 2, r << 2, n, state.Y, toState: true);
        if (!_monochrome)
        {
            CopyRegion(_recon.U, _source.ChromaWidth, c << 1, r << 1, n >> 1, state.U, toState: true);
            CopyRegion(_recon.V, _source.ChromaWidth, c << 1, r << 1, n >> 1, state.V, toState: true);
        }

        SaveContexts(state, r, c, n);
        var units = n >> 3;
        for (var row = 0; row < units; row++)
        {
            var at = Unit(r, c) + (row * _blockCols);
            _modes.AsSpan(at, units).CopyTo(state.Modes.AsSpan(row * units));
            _skips.AsSpan(at, units).CopyTo(state.Skips.AsSpan(row * units));
            _sizes.AsSpan(at, units).CopyTo(state.Sizes.AsSpan(row * units));
            _txTypes.AsSpan(at, units).CopyTo(state.TxTypes.AsSpan(row * units));
            _txSizes.AsSpan(at, units).CopyTo(state.TxSizes.AsSpan(row * units));
            _uvModes.AsSpan(at, units).CopyTo(state.UvModes.AsSpan(row * units));
            _segments.AsSpan(at, units).CopyTo(state.Segments.AsSpan(row * units));
        }
    }

    private void Restore(Av1BlockState state, int r, int c, int n)
    {
        CopyRegion(_recon.Y, _source.LumaWidth, c << 2, r << 2, n, state.Y, toState: false);
        if (!_monochrome)
        {
            CopyRegion(_recon.U, _source.ChromaWidth, c << 1, r << 1, n >> 1, state.U, toState: false);
            CopyRegion(_recon.V, _source.ChromaWidth, c << 1, r << 1, n >> 1, state.V, toState: false);
        }

        RestoreContexts(state, r, c, n);
        var units = n >> 3;
        for (var row = 0; row < units; row++)
        {
            var at = Unit(r, c) + (row * _blockCols);
            state.Modes.AsSpan(row * units, units).CopyTo(_modes.AsSpan(at));
            state.Skips.AsSpan(row * units, units).CopyTo(_skips.AsSpan(at));
            state.Sizes.AsSpan(row * units, units).CopyTo(_sizes.AsSpan(at));
            state.TxTypes.AsSpan(row * units, units).CopyTo(_txTypes.AsSpan(at));
            state.TxSizes.AsSpan(row * units, units).CopyTo(_txSizes.AsSpan(at));
            state.UvModes.AsSpan(row * units, units).CopyTo(_uvModes.AsSpan(at));
            state.Segments.AsSpan(row * units, units).CopyTo(_segments.AsSpan(at));
        }
    }

    private void SaveContexts(Av1BlockState state, int r, int c, int n)
    {
        for (var plane = 0; plane < 3; plane++)
        {
            var shift = plane == 0 ? 0 : 1;
            var cells = (n >> 2) >> shift;
            AboveContext(plane, c >> shift, cells).CopyTo(state.Above[plane]);
            LeftContext(plane, r >> shift, cells).CopyTo(state.Left[plane]);
        }
    }

    private void RestoreContexts(Av1BlockState state, int r, int c, int n)
    {
        for (var plane = 0; plane < 3; plane++)
        {
            var shift = plane == 0 ? 0 : 1;
            var cells = (n >> 2) >> shift;
            state.Above[plane].AsSpan(0, cells).CopyTo(AboveContext(plane, c >> shift, cells));
            state.Left[plane].AsSpan(0, cells).CopyTo(LeftContext(plane, r >> shift, cells));
        }
    }

    private static void CopyRegion(byte[] plane, int stride, int x, int y, int n, byte[] state, bool toState)
    {
        for (var row = 0; row < n; row++)
        {
            var inPlane = plane.AsSpan(((y + row) * stride) + x, n);
            var inState = state.AsSpan(row * n, n);
            if (toState)
                inPlane.CopyTo(inState);
            else
                inState.CopyTo(inPlane);
        }
    }
}
