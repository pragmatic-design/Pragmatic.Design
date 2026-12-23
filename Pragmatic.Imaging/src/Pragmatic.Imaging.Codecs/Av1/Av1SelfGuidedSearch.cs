// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.Buffers;
using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     Chooses the self-guided filter of a loop restoration unit, as libaom's <c>search_selfguided_restoration</c> does:
///     for each of the 16 parameter sets the two guided passes run over the unit, and the projection weights that bring
///     their result closest to the source are solved by least squares (<c>get_proj_subspace</c>), then rounded and clamped
///     as they are coded; the set whose error and bits cost least is kept.
/// </summary>
/// <remarks>
///     The passes run on each stripe's own window, as the decoder runs them, so what is measured is what the decoder
///     shows. The error of every set is read from the least-squares sums, exactly but for the final rounding of each
///     sample; the kept set is then filtered and its error measured sample by sample. The three steps are apart because
///     only the choice depends on the unit before (its weights are the reference the bits are priced against): the
///     candidates and the measure of each unit can run at the same time as other units' (<see cref="Av1RestorationSearch" />).
/// </remarks>
internal sealed class Av1SelfGuidedSearch
{
    /// <summary>The parameter sets, <c>SGRPROJ_PARAMS</c>.</summary>
    public const int Sets = 16;

    private const int ProjectionBits = 7;
    private const int RestorationBits = 4;

    private int[] _scratch = [];
    private byte[] _filtered = [];

    /// <summary>
    ///     The candidates of the unit in <paramref name="windows" />, whose source is <paramref name="source" />,
    ///     <paramref name="stride" /> samples a row: for each set its estimated error, into <paramref name="errors" />, and
    ///     its two coded weights, into <paramref name="weights" />.
    /// </summary>
    public void Candidates(Av1RestorationWindows windows, byte[] source, int stride, Span<double> errors, Span<int> weights)
    {
        Reserve(windows.Width);
        for (var set = 0; set < Sets; set++)
        {
            var (h00, h01, h11, c0, c1, tt) = Sums(windows, source, stride, set);
            var (xqd0, xqd1) = Quantize(set, h00, h01, h11, c0, c1);
            var (w0, w1) = Av1SelfGuidedFilter.Weights(set, xqd0, xqd1);
            // e = 128 t - w0 f0 - w1 f1 at 2^11 times the sample's scale; a pass that does not run has a weight of zero.
            var (first, second) = Av1SelfGuidedFilter.PassesOf(set);
            double a = first ? w0 : 0;
            double b = second ? w1 : 0;
            var scaled = (16384.0 * tt) - (256.0 * ((a * c0) + (b * c1))) + (a * a * h00) + (2 * a * b * h01) + (b * b * h11);
            errors[set] = scaled / (2048.0 * 2048.0);
            weights[2 * set] = xqd0;
            weights[(2 * set) + 1] = xqd1;
        }
    }

    /// <summary>The candidate whose error and bits, priced against <paramref name="reference" />, cost least.</summary>
    public static (int Set, int Xqd0, int Xqd1) Choose(
        ReadOnlySpan<double> errors, ReadOnlySpan<int> weights, double lambda, ReadOnlySpan<int> reference)
    {
        var bestCost = double.MaxValue;
        (int, int, int) best = default;
        Span<int> scratchReference = stackalloc int[Av1RestorationCoder.SelfGuidedValues];
        for (var set = 0; set < Sets; set++)
        {
            var xqd0 = weights[2 * set];
            var xqd1 = weights[(2 * set) + 1];
            reference.CopyTo(scratchReference);
            var cost = errors[set] + (lambda * Av1RestorationCoder.WriteSelfGuided(null, set, xqd0, xqd1, scratchReference));
            if (cost >= bestCost)
                continue;
            bestCost = cost;
            best = (set, xqd0, xqd1);
        }

        return best;
    }

    /// <summary>Gives the scratch back to the pool.</summary>
    public void Release()
    {
        if (_scratch.Length > 0)
            ArrayPool<int>.Shared.Return(_scratch);
        if (_filtered.Length > 0)
            ArrayPool<byte>.Shared.Return(_filtered);
        _scratch = [];
        _filtered = [];
    }

    // The least-squares sums of a parameter set over the unit: with u the sample and s the source, both at
    // SGRPROJ_RST_BITS, f the passes' results less u and t = s - u, the sums of f f, f t and t t.
    private (long H00, long H01, long H11, long C0, long C1, long Tt) Sums(
        Av1RestorationWindows windows, byte[] source, int stride, int set)
    {
        long h00 = 0, h01 = 0, h11 = 0, c0 = 0, c1 = 0, tt = 0;
        var width = windows.Width;
        for (var stripe = 0; stripe < windows.Count; stripe++)
        {
            var rows = windows.Rows(stripe);
            Av1SelfGuidedFilter.Passes(windows.Window(stripe), windows.Stride, width, rows, set, _scratch);
            ReadOnlySpan<int> first = Av1SelfGuidedFilter.First(_scratch, width, rows);
            ReadOnlySpan<int> second = Av1SelfGuidedFilter.Second(_scratch, width, rows);
            var (runsFirst, runsSecond) = Av1SelfGuidedFilter.PassesOf(set);
            for (var y = 0; y < rows; y++)
            {
                var from = source.AsSpan(((windows.Top(stripe) + y) * stride) + windows.Left, width);
                for (var x = 0; x < width; x++)
                {
                    var u = windows.At(stripe, y, x) << RestorationBits;
                    long t = (from[x] << RestorationBits) - u;
                    long f0 = runsFirst ? first[(y * width) + x] - u : 0;
                    long f1 = runsSecond ? second[(y * width) + x] - u : 0;
                    h00 += f0 * f0;
                    h01 += f0 * f1;
                    h11 += f1 * f1;
                    c0 += f0 * t;
                    c1 += f1 * t;
                    tt += t * t;
                }
            }
        }

        return (h00, h01, h11, c0, c1, tt);
    }

    // get_proj_subspace and encode_xq: the weights that solve the least squares, then the values coded for them.
    private static (int Xqd0, int Xqd1) Quantize(int set, long h00, long h01, long h11, long c0, long c1)
    {
        var (first, second) = Av1SelfGuidedFilter.PassesOf(set);
        double x0 = 0, x1 = 0;
        if (first && second)
        {
            var det = ((double)h00 * h11) - ((double)h01 * h01);
            if (Math.Abs(det) > 1e-9 * Math.Max(1.0, (double)h00 * h11))
            {
                x0 = (((double)h11 * c0) - ((double)h01 * c1)) / det;
                x1 = (((double)h00 * c1) - ((double)h01 * c0)) / det;
            }
        }
        else if (first && h00 > 0)
        {
            x0 = (double)c0 / h00;
        }
        else if (second && h11 > 0)
        {
            x1 = (double)c1 / h11;
        }

        var xq0 = (int)Math.Round(x0 * (1 << ProjectionBits));
        var xq1 = (int)Math.Round(x1 * (1 << ProjectionBits));
        if (!first)
            return (0, Math.Clamp((1 << ProjectionBits) - xq1, -32, 95));
        var xqd0 = Math.Clamp(xq0, -96, 31);
        return !second
            ? (xqd0, Math.Clamp((1 << ProjectionBits) - xqd0, -32, 95))
            : (xqd0, Math.Clamp((1 << ProjectionBits) - xqd0 - xq1, -32, 95));
    }

    /// <summary>The filter of set <paramref name="set" /> applied to the unit as the decoder applies it, and its squared error against the source.</summary>
    public long Measure(Av1RestorationWindows windows, byte[] source, int stride, int set, int xqd0, int xqd1)
    {
        Reserve(windows.Width);
        var (w0, w1) = Av1SelfGuidedFilter.Weights(set, xqd0, xqd1);
        var width = windows.Width;
        long error = 0;
        for (var stripe = 0; stripe < windows.Count; stripe++)
        {
            var rows = windows.Rows(stripe);
            var window = windows.Window(stripe);
            Av1SelfGuidedFilter.Passes(window, windows.Stride, width, rows, set, _scratch);
            Av1SelfGuidedFilter.Project(window, windows.Stride, width, rows, set, w0, w1,
                Av1SelfGuidedFilter.First(_scratch, width, rows), Av1SelfGuidedFilter.Second(_scratch, width, rows),
                _filtered, width);
            error += Av1WienerSearch.SquaredError(_filtered, width, rows, source, stride, windows.Left, windows.Top(stripe));
        }

        return error;
    }

    /// <summary>Takes from the pool, on the calling thread, the scratch for units up to <paramref name="width" /> columns.</summary>
    public void Reserve(int width)
    {
        var length = Av1SelfGuidedFilter.ScratchLength(width, Av1RestorationPlane.StripeRows);
        if (_scratch.Length < length)
        {
            Release();
            _scratch = ArrayPool<int>.Shared.Rent(length);
        }

        if (_filtered.Length < width * Av1RestorationPlane.StripeRows)
        {
            if (_filtered.Length > 0)
                ArrayPool<byte>.Shared.Return(_filtered);
            _filtered = ArrayPool<byte>.Shared.Rent(width * Av1RestorationPlane.StripeRows);
        }
    }
}
