// Follows rav1e (BSD-2-Clause, Copyright (c) 2017-2023 the rav1e contributors): see THIRD-PARTY-NOTICES.md.
using System.Buffers;
using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     Adaptive quantization by segment, as rav1e's psychovisual tune does it: each 8×8 block of the source luma gets a
///     weight from its variance (<c>ssim_boost</c>), high where the block is flat and SSIM notices every error, low where
///     texture hides them. The weights, normalized to a geometric mean of one, are clustered into at most eight segments,
///     each with the quantizer that weight asks for (Q / √weight), and a block is coded in the segment nearest the mean
///     weight of its 8×8s. The base quantizer moves by the frame's mean weight, so that the quality setting keeps its
///     meaning on a flat image and on a busy one.
/// </summary>
internal sealed class Av1Segmentation
{
    /// <summary>MAX_SEGMENTS.</summary>
    public const int MostSegments = 8;

    // ssim_boost's constants: when the source and the reconstruction have the same variance v, the weight is
    // (C1 / C3) (2v + C2) / √(C1² + v²), about (v / 2)^(-1/3) once v is large.
    private const double C1 = 3355;
    private const double C2 = 16128;
    private const double C3 = 12338;

    // The log2 of a weight in Q11, as rav1e clusters them.
    private const double LogScale = 2048;

    private readonly int[] _qIndex = new int[MostSegments];
    private readonly int[] _dcStep = new int[MostSegments];
    private readonly int[] _acStep = new int[MostSegments];

    // threshold[i] separates segment i from i + 1: a block whose mean weight is at least threshold[i] goes no further.
    private readonly double[] _threshold = new double[MostSegments - 1];

    private float[] _weights = [];
    private int _blockCols;

    /// <summary>
    ///     Whether the frame codes segments at all: not for a frame of a single 8×8 block, which takes the requested
    ///     quantizer and codes no segment.
    /// </summary>
    public bool Enabled { get; private set; }

    /// <summary>The frame's <c>base_q_idx</c>, moved from the requested one by the mean weight.</summary>
    public int BaseQIndex { get; private set; }

    /// <summary>How many segments are in use: <c>LastActiveSegId</c> plus one.</summary>
    public int Count { get; private set; }

    /// <summary>The <c>qindex</c> of segment <paramref name="segment" />.</summary>
    public int QIndex(int segment) => _qIndex[segment];

    public int DcStep(int segment) => _dcStep[segment];

    public int AcStep(int segment) => _acStep[segment];

    /// <summary>Weighs <paramref name="source" />'s 8×8 blocks and chooses the segments for <paramref name="qIndex" />.</summary>
    public void Plan(Av1Planes source, int qIndex)
    {
        _blockCols = source.LumaWidth >> 3;
        var blocks = _blockCols * (source.LumaHeight >> 3);
        Enabled = blocks > 1;
        if (!Enabled)
        {
            Single(qIndex);
            return;
        }

        _weights = ArrayPool<float>.Shared.Rent(blocks);
        var logs = ArrayPool<short>.Shared.Rent(blocks);
        try
        {
            var meanLog = Weigh(source, blocks);
            var sorted = logs.AsSpan(0, blocks);
            for (var i = 0; i < blocks; i++)
            {
                // Normalized to a geometric mean of one, as compute_spatiotemporal_scores leaves them.
                _weights[i] = (float)Math.Pow(2, Math.Log2(_weights[i]) - meanLog);
                sorted[i] = (short)Math.Round(Math.Log2(_weights[i]) * LogScale);
            }

            sorted.Sort();

            // The quantizer moves by the inverse square root of the mean weight (log_isqrt_mean_scale).
            BaseQIndex = Math.Max(1, NearestQIndex(Av1Quantizer.AcStep(qIndex) * Math.Pow(2, -0.5 * meanLog)));
            Span<int> centroids = stackalloc int[MostSegments];
            Count = Cluster(sorted, centroids);
            SetSegments(centroids[..Count]);
        }
        finally
        {
            ArrayPool<short>.Shared.Return(logs);
        }
    }

    /// <summary>The segment of the <paramref name="units" />-square of 8×8s whose top left is the 8×8 <paramref name="unit" />.</summary>
    public int SegmentOf(int unit, int units)
    {
        if (!Enabled)
            return 0;
        var sum = 0.0;
        for (var row = 0; row < units; row++)
        {
            var from = _weights.AsSpan(unit + (row * _blockCols), units);
            foreach (var weight in from)
                sum += weight;
        }

        var mean = sum / (units * units);
        var segment = 0;
        while (segment < Count - 1 && mean < _threshold[segment])
            segment++;
        return segment;
    }

    public void Release()
    {
        if (_weights.Length > 0)
            ArrayPool<float>.Shared.Return(_weights);
        _weights = [];
    }

    private void Single(int qIndex)
    {
        BaseQIndex = qIndex;
        Count = 1;
        _qIndex[0] = qIndex;
        _dcStep[0] = Av1Quantizer.DcStep(qIndex);
        _acStep[0] = Av1Quantizer.AcStep(qIndex);
    }

    // Each 8×8's weight into _weights, and the mean of their log2s.
    private double Weigh(Av1Planes source, int blocks)
    {
        var stride = source.LumaWidth;
        var luma = source.Y;
        var logSum = 0.0;
        for (var b = 0; b < blocks; b++)
        {
            var origin = ((b / _blockCols) * 8 * stride) + ((b % _blockCols) * 8);
            long sum = 0;
            long squares = 0;
            for (var row = 0; row < 8; row++)
            {
                foreach (var sample in luma.AsSpan(origin + (row * stride), 8))
                {
                    sum += sample;
                    squares += sample * sample;
                }
            }

            var variance = squares - (((sum * sum) + 32) >> 6);
            var weight = C1 / C3 * ((2.0 * variance) + C2) / Math.Sqrt((C1 * C1) + ((double)variance * variance));
            _weights[b] = (float)weight;
            logSum += Math.Log2(weight);
        }

        return logSum / blocks;
    }

    // segmentation_optimize_inner(): the k-means of the log weights for k from 3 to 8, keeping the k whose centroids
    // are most evenly spaced, the smaller k on a tie. Returns k, the centroids ascending.
    private static int Cluster(ReadOnlySpan<short> sorted, Span<int> best)
    {
        Span<int> centroids = stackalloc int[MostSegments];
        var bestVariance = long.MaxValue;
        var bestK = 3;
        for (var k = MostSegments; k >= 3; k--)
        {
            var these = centroids[..k];
            KMeans(sorted, these);
            var variance = SpacingVariance(these);
            if (variance <= bestVariance)
            {
                bestVariance = variance;
                bestK = k;
                these.CopyTo(best);
            }
        }

        return bestK;
    }

    private static long SpacingVariance(ReadOnlySpan<int> centroids)
    {
        Span<long> delta = stackalloc long[MostSegments - 1];
        var count = centroids.Length - 1;
        long sum = 0;
        for (var i = 0; i < count; i++)
        {
            delta[i] = centroids[i] - centroids[i + 1];
            sum += delta[i];
        }

        var mean = sum / count;
        long variance = 0;
        for (var i = 0; i < count; i++)
            variance += (delta[i] - mean) * (delta[i] - mean);
        return variance;
    }

    // rav1e's kmeans() on a sorted slice: each cluster a range of it, the boundaries moved to the midpoints of the means
    // until no mean changes, at most twice the bit length of the slice's size times.
    private static void KMeans(ReadOnlySpan<short> data, Span<int> means)
    {
        var k = means.Length;
        Span<int> low = stackalloc int[k];
        Span<int> high = stackalloc int[k];
        Span<long> sum = stackalloc long[k];
        for (var i = 0; i < k; i++)
        {
            low[i] = i * (data.Length - 1) / (k - 1);
            means[i] = data[low[i]];
        }

        low.CopyTo(high);
        sum.Clear();
        high[k - 1] = data.Length;
        sum[k - 1] = means[k - 1];
        var limit = 2 * (32 - BitOperations.LeadingZeroCount((uint)data.Length));
        for (var iteration = 0; iteration < limit; iteration++)
        {
            for (var i = 0; i < k - 1; i++)
                Scan(ref high[i], ref low[i + 1], sum.Slice(i, 2), data, (means[i + 1] + means[i] + 1) >> 1);
            var changed = false;
            for (var i = 0; i < k; i++)
            {
                long count = high[i] - low[i];
                if (count == 0)
                    continue;
                var mean = (int)((sum[i] + (count >> 1)) / count);
                changed |= means[i] != mean;
                means[i] = mean;
            }

            if (!changed)
                break;
        }
    }

    // Moves the upper end of one cluster and the lower end of the next to the threshold t, keeping their sums.
    private static void Scan(ref int high, ref int low, Span<long> sum, ReadOnlySpan<short> data, int t)
    {
        var n = high;
        var s = sum[0];
        while (n > 0 && data[n - 1] > t)
            s -= data[--n];
        while (n < data.Length && data[n] <= t)
            s += data[n++];
        high = n;
        sum[0] = s;

        n = low;
        s = sum[1];
        while (n < data.Length && data[n] < t)
            s -= data[n++];
        while (n > 0 && data[n - 1] >= t)
            s += data[--n];
        low = n;
        sum[1] = s;
    }

    // Each centroid, heaviest first, gets the qindex nearest Q / √weight; the thresholds sit where two neighbouring
    // segments' quantizers ask for the same weight (update_threshold).
    private void SetSegments(ReadOnlySpan<int> centroids)
    {
        var baseStep = (double)Av1Quantizer.AcStep(BaseQIndex);
        for (var s = 0; s < Count; s++)
        {
            var weight = Math.Pow(2, centroids[Count - 1 - s] / LogScale);
            var qIndex = Math.Max(1, NearestQIndex(baseStep / Math.Sqrt(weight)));
            _qIndex[s] = qIndex;
            _dcStep[s] = Av1Quantizer.DcStep(qIndex);
            _acStep[s] = Av1Quantizer.AcStep(qIndex);
        }

        for (var s = 0; s < Count - 1; s++)
            _threshold[s] = baseStep * baseStep / ((double)_acStep[s] * _acStep[s + 1]);
    }

    // select_ac_qi(): the qindex whose AC step is nearest step in the log domain.
    private static int NearestQIndex(double step)
    {
        if (step <= Av1Quantizer.AcStep(0))
            return 0;
        if (step >= Av1Quantizer.AcStep(255))
            return 255;
        var above = 1;
        while (Av1Quantizer.AcStep(above) < step)
            above++;
        var below = above - 1;
        return step * step < (double)Av1Quantizer.AcStep(below) * Av1Quantizer.AcStep(above) ? below : above;
    }
}
