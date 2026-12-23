using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Pragmatic.Imaging.Codecs.Av1;

internal sealed partial class Av1TileEncoder
{
    // Mode_To_Txfm: the transform type a chroma block takes from its mode, by intra mode, as the symbols of the reduced
    // set code them (every one of them is in it).
    private static ReadOnlySpan<byte> ModeToTxfm =>
    [
        Av1Transform.DctDct, Av1Transform.AdstDct, Av1Transform.DctAdst, Av1Transform.DctDct, Av1Transform.AdstAdst,
        Av1Transform.AdstDct, Av1Transform.DctAdst, Av1Transform.DctAdst, Av1Transform.AdstDct, Av1Transform.AdstAdst,
        Av1Transform.AdstDct, Av1Transform.DctAdst, Av1Transform.AdstAdst, Av1Transform.DctDct,
    ];

    // MAX_ANGLE_DELTA: an angle delta's symbol is the delta plus this.
    private const int MaxAngleDelta = 3;

    // Intra_Mode_Context: the context a neighbour's luma mode gives intra_frame_y_mode.
    private static ReadOnlySpan<byte> ModeContext => [0, 1, 2, 3, 4, 4, 4, 4, 3, 0, 1, 2, 0];

    // The predictions tried first: every mode the encoder uses, the directional ones at their base angle. The angle
    // deltas are then tried for the nearest directional mode alone, as libaom narrows its angle search.
    private static ReadOnlySpan<byte> Candidates =>
    [
        Av1IntraPredictor.Dc, Av1IntraPredictor.Vertical, Av1IntraPredictor.Horizontal, Av1IntraPredictor.D135,
        Av1IntraPredictor.D113, Av1IntraPredictor.D157, Av1IntraPredictor.Smooth, Av1IntraPredictor.SmoothVertical,
        Av1IntraPredictor.SmoothHorizontal, Av1IntraPredictor.Paeth,
    ];

    // The angle deltas a directional mode is refined with: those whose angle stays strictly between 90 and 180 degrees
    // (Av1IntraPredictor), so V_PRED turns only towards H_PRED and H_PRED only towards V_PRED.
    private static ReadOnlySpan<sbyte> Deltas(int mode) => mode switch
    {
        Av1IntraPredictor.Vertical => [1, 2, 3],
        Av1IntraPredictor.Horizontal => [-3, -2, -1],
        _ => [-3, -2, -1, 1, 2, 3],
    };

    // The levels of the block being coded, by plane: luma one transform block after another in raster order, each in the
    // horizontal-first layout of its transform; chroma that of its one transform.
    private readonly int[] _levelsY = new int[32 * 32];
    private readonly int[] _levelsU = new int[16 * 16];
    private readonly int[] _levelsV = new int[16 * 16];

    // intra_frame_mode_info() of the n-square block at 4×4 row r and column c, then its transform depth and its residual:
    // every decision is taken first, since skip is coded before anything it depends on. Luma is transformed in squares of
    // txN, each predicted from what the ones before it reconstructed (TX_MODE_SELECT), with txType; chroma whole, with
    // half the block's size and the type its mode implies. Coding a block again with the choices the search made rebuilds
    // the reconstruction the search made.
    private void Block<TSink>(ref TSink sink, int r, int c, int n, int prediction, int txType, int uvPrediction, int txN)
        where TSink : IAv1SymbolSink
    {
        var mode = Av1IntraPredictor.ModeOf(prediction);
        var unit = Unit(r, c);
        var above = HasAbove(r) ? unit - _blockCols : -1;
        var left = HasLeft(c) ? unit - 1 : -1;
        var x = c << 2;
        var y = r << 2;
        var half = n >> 1;
        var perSide = n / txN;
        var txArea = txN * txN;
        var segment = UseSegment(r, c, n);

        Span<byte> predictionY = stackalloc byte[txArea];
        Span<byte> predictionU = stackalloc byte[half * half];
        Span<byte> predictionV = stackalloc byte[half * half];

        var smoothY = SmoothNeighbour(_modes, r, c);
        var smoothUv = SmoothNeighbour(_uvModes, r, c);
        var anyY = false;
        for (var ty = 0; ty < perSide; ty++)
        {
            for (var tx = 0; tx < perSide; tx++)
            {
                var px = x + (tx * txN);
                var py = y + (ty * txN);
                Av1IntraPredictor.Predict(
                    prediction, _recon.Y, _source.LumaWidth, px, py, txN, HasAbove(r) || ty > 0, HasLeft(c) || tx > 0,
                    smoothY, predictionY);
                anyY |= Residual(
                    _source.Y, _recon.Y, _source.LumaWidth, px, py, txN, txType, predictionY,
                    _levelsY.AsSpan(((ty * perSide) + tx) * txArea, txArea));
            }
        }

        var chromaStride = _source.ChromaWidth;
        var uvMode = Av1IntraPredictor.ModeOf(uvPrediction);
        var (alphaU, alphaV) = (0, 0);
        var uvType = ModeToTxfm[uvMode];
        var (anyU, anyV) = (false, false);
        if (!_monochrome)
        {
            if (uvMode == UvCfl)
                (alphaU, alphaV) = PredictCfl(x, y, half, HasAbove(r), HasLeft(c), predictionU, predictionV);
            else
            {
                Av1IntraPredictor.Predict(uvPrediction, _recon.U, chromaStride, x >> 1, y >> 1, half, HasAbove(r), HasLeft(c), smoothUv, predictionU);
                Av1IntraPredictor.Predict(uvPrediction, _recon.V, chromaStride, x >> 1, y >> 1, half, HasAbove(r), HasLeft(c), smoothUv, predictionV);
            }

            anyU = Residual(_source.U, _recon.U, chromaStride, x >> 1, y >> 1, half, uvType, predictionU, _levelsU);
            anyV = Residual(_source.V, _recon.V, chromaStride, x >> 1, y >> 1, half, uvType, predictionV, _levelsV);
        }

        var skip = !anyY && !anyU && !anyV;

        var skipContext = (above >= 0 && _skips[above] ? 1 : 0) + (left >= 0 && _skips[left] ? 1 : 0);
        sink.Symbol(skip ? 1 : 0, _cdfs.Skip(skipContext));
        var coded = WriteSegment(ref sink, r, c, skip, segment);
        if (!skip)
            sink.CdefPoint();
        var aboveMode = above >= 0 ? Av1IntraPredictor.ModeOf(_modes[above]) : Av1IntraPredictor.Dc;
        var leftMode = left >= 0 ? Av1IntraPredictor.ModeOf(_modes[left]) : Av1IntraPredictor.Dc;
        sink.Symbol(mode, _cdfs.KfYMode(ModeContext[aboveMode], ModeContext[leftMode]));
        if (Av1IntraPredictor.IsDirectional(mode))
        {
            sink.Symbol(
                Av1IntraPredictor.AngleDeltaOf(prediction) + MaxAngleDelta, _cdfs.AngleDelta(mode - Av1IntraPredictor.Vertical));
        }

        if (!_monochrome)
        {
            sink.Symbol(uvMode, _cdfs.UvMode(mode));
            if (uvMode == UvCfl)
                WriteCflAlphas(ref sink, alphaU, alphaV);
            else if (Av1IntraPredictor.IsDirectional(uvMode))
            {
                sink.Symbol(
                    Av1IntraPredictor.AngleDeltaOf(uvPrediction) + MaxAngleDelta,
                    _cdfs.AngleDelta(uvMode - Av1IntraPredictor.Vertical));
            }
        }

        // tx_depth: how many times the largest transform the block allows is halved.
        sink.Symbol(BitOperations.Log2((uint)(n / txN)), _cdfs.TxDepth(n, TxDepthContext(above, left, n)));

        if (skip)
        {
            // reset_block_context(): a skipped block leaves no levels for its neighbours.
            SetLevelContext(0, c, r, n, 0);
            SetLevelContext(1, c >> 1, r >> 1, half, 0);
            SetLevelContext(2, c >> 1, r >> 1, half, 0);
        }
        else
        {
            var txUnits = txN >> 2;
            for (var ty = 0; ty < perSide; ty++)
            {
                for (var tx = 0; tx < perSide; tx++)
                {
                    var x4 = c + (tx * txUnits);
                    var y4 = r + (ty * txUnits);
                    var levels = _levelsY.AsSpan(((ty * perSide) + tx) * txArea, txArea);
                    SetLevelContext(0, x4, y4, txN, Coefficients(ref sink, 0, x4, y4, txN, levels, mode, txType, txN == n));
                }
            }

            if (!_monochrome)
            {
                SetLevelContext(1, c >> 1, r >> 1, half, Coefficients(ref sink, 1, c >> 1, r >> 1, half, _levelsU, mode, uvType, true));
                SetLevelContext(2, c >> 1, r >> 1, half, Coefficients(ref sink, 2, c >> 1, r >> 1, half, _levelsV, mode, uvType, true));
            }
        }

        var units = n >> 3;
        var size = (byte)(BitOperations.Log2((uint)n) - 3);
        var txSize = (byte)(BitOperations.Log2((uint)txN) - 2);
        for (var row = 0; row < units; row++)
        {
            var at = unit + (row * _blockCols);
            _modes.AsSpan(at, units).Fill((byte)prediction);
            _skips.AsSpan(at, units).Fill(skip);
            _sizes.AsSpan(at, units).Fill(size);
            _txTypes.AsSpan(at, units).Fill((byte)txType);
            _txSizes.AsSpan(at, units).Fill(txSize);
            _uvModes.AsSpan(at, units).Fill((byte)uvPrediction);
            _segments.AsSpan(at, units).Fill((byte)coded);
        }
    }

    // tx_depth's context: whether the transform above is at least as wide as the largest this block allows, and the one
    // to the left as tall, counting a neighbour outside the tile as narrower.
    private int TxDepthContext(int above, int left, int n)
    {
        var context = 0;
        if (above >= 0 && 4 << _txSizes[above] >= n)
            context++;
        if (left >= 0 && 4 << _txSizes[left] >= n)
            context++;
        return context;
    }

    // get_intra_edge_filter_type for the block at 4×4 row r and column c, from the luma or the chroma modes: whether the
    // block above or the one to the left, inside the tile, predicts with a smooth mode.
    private bool SmoothNeighbour(byte[] modes, int r, int c)
    {
        var unit = Unit(r, c);
        return (HasAbove(r) && Av1IntraPredictor.IsSmooth(Av1IntraPredictor.ModeOf(modes[unit - _blockCols])))
            || (HasLeft(c) && Av1IntraPredictor.IsSmooth(Av1IntraPredictor.ModeOf(modes[unit - 1])));
    }

    // The chroma prediction nearest the source in both planes by the sum of absolute differences.
    private int ChooseUvMode(int r, int c, int n)
    {
        Span<byte> ranked = stackalloc byte[1];
        Rank(
            _source.U, _recon.U, _source.V, _recon.V, _source.ChromaWidth, c << 1, r << 1, n, HasAbove(r), HasLeft(c),
            SmoothNeighbour(_uvModes, r, c), ranked);
        return ranked[0];
    }

    // The luma predictions nearest the source by the sum of absolute differences, nearest first, as many as ranked holds.
    private void RankModes(int r, int c, int n, Span<byte> ranked) =>
        Rank(
            _source.Y, _recon.Y, null, null, _source.LumaWidth, c << 2, r << 2, n, HasAbove(r), HasLeft(c),
            SmoothNeighbour(_modes, r, c), ranked);

    // The predictions nearest the source by the sum of absolute differences over one plane, or two read with the same
    // prediction, nearest first, as many as ranked holds: the candidates, then the angle deltas of the nearest
    // directional one among them.
    private static void Rank(
        byte[] source, byte[] recon, byte[]? source2, byte[]? recon2, int stride, int x, int y, int n, bool haveAbove,
        bool haveLeft, bool smooth, Span<byte> ranked)
    {
        Span<byte> candidate = stackalloc byte[n * n];
        Span<int> costs = stackalloc int[ranked.Length];
        costs.Fill(int.MaxValue);
        var directional = -1;
        var directionalCost = int.MaxValue;
        foreach (var mode in Candidates)
        {
            var isDirectional = Av1IntraPredictor.IsDirectional(mode);
            var bound = isDirectional ? Math.Max(costs[^1], directionalCost) : costs[^1];
            var cost = Sad(source, recon, stride, x, y, n, haveAbove, haveLeft, smooth, mode, candidate, bound);
            if (source2 is not null && cost < bound)
                cost += Sad(source2, recon2!, stride, x, y, n, haveAbove, haveLeft, smooth, mode, candidate, bound - cost);
            if (isDirectional && cost < directionalCost)
            {
                directional = mode;
                directionalCost = cost;
            }

            Insert(ranked, costs, mode, cost);
        }

        if (directional < 0)
            return;
        foreach (var delta in Deltas(directional))
        {
            var prediction = Av1IntraPredictor.With(directional, delta);
            var bound = costs[^1];
            var cost = Sad(source, recon, stride, x, y, n, haveAbove, haveLeft, smooth, prediction, candidate, bound);
            if (source2 is not null && cost < bound)
                cost += Sad(source2, recon2!, stride, x, y, n, haveAbove, haveLeft, smooth, prediction, candidate, bound - cost);
            Insert(ranked, costs, prediction, cost);
        }
    }

    // The sum of absolute differences between the source and a prediction, stopped once it reaches bound.
    private static int Sad(
        byte[] source, byte[] recon, int stride, int x, int y, int n, bool haveAbove, bool haveLeft, bool smooth,
        int prediction, Span<byte> candidate, int bound)
    {
        Av1IntraPredictor.Predict(prediction, recon, stride, x, y, n, haveAbove, haveLeft, smooth, candidate);
        var cost = 0;
        for (var row = 0; row < n && cost < bound; row++)
        {
            var from = source.AsSpan(((y + row) * stride) + x, n);
            var predicted = candidate.Slice(row * n, n);
            if (n < 16)
            {
                for (var col = 0; col < n; col++)
                    cost += Math.Abs(from[col] - predicted[col]);
                continue;
            }

            // Sixteen samples at a time: each lane of the widened sum holds at most 2 * 255 per 16 columns, 64 at most.
            var sum = Vector128<ushort>.Zero;
            for (var col = 0; col < n; col += 16)
            {
                var a = Vector128.Create(from.Slice(col, 16));
                var b = Vector128.Create(predicted.Slice(col, 16));
                var difference = Vector128.Max(a, b) - Vector128.Min(a, b);
                sum += Vector128.WidenLower(difference) + Vector128.WidenUpper(difference);
            }

            cost += Vector128.Sum(sum);
        }

        return cost;
    }

    private static void Insert(Span<byte> ranked, Span<int> costs, int prediction, int cost)
    {
        if (cost >= costs[^1])
            return;
        var at = ranked.Length - 1;
        while (at > 0 && costs[at - 1] > cost)
        {
            costs[at] = costs[at - 1];
            ranked[at] = ranked[at - 1];
            at--;
        }

        costs[at] = cost;
        ranked[at] = (byte)prediction;
    }

    // The levels of the block's residual against prediction, and its reconstruction written where the decoder will
    // write it: the prediction plus the inverse transform of the dequantized levels. Returns whether any level is not zero.
    // The buffers are written whole before they are read (Quantize clears what it does not set), so they are not zeroed.
    [SkipLocalsInit]
    private bool Residual(
        byte[] source, byte[] recon, int stride, int x, int y, int n, int txType, ReadOnlySpan<byte> prediction, Span<int> levels)
    {
        var area = n * n;
        Span<int> residual = stackalloc int[area];
        Span<double> coefficients = stackalloc double[area];
        Span<int> dequantized = stackalloc int[area];
        for (var row = 0; row < n; row++)
        {
            var from = source.AsSpan(((y + row) * stride) + x, n);
            var predicted = prediction.Slice(row * n, n);
            for (var col = 0; col < n; col++)
                residual[(row * n) + col] = from[col] - predicted[col];
        }

        Av1Transform.Forward(residual, n, txType, coefficients);

        var any = Quantize(coefficients, n, levels, dequantized);
        var target = recon.AsSpan((y * stride) + x);
        for (var row = 0; row < n; row++)
            prediction.Slice(row * n, n).CopyTo(target.Slice(row * stride, n));
        if (any)
            Av1Transform.InverseAdd(dequantized, n, txType, target, stride);
        return any;
    }
}
