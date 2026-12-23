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
///     sample; the kept set is then filtered and its error measured sample by sample.
/// </remarks>
internal sealed class Av1SelfGuidedSearch
{
    private const int Sets = 16;
    private const int ProjectionBits = 7;
    private const int RestorationBits = 4;

    private int[] _scratch = [];
    private byte[] _filtered = [];

    /// <summary>The kept parameter set.</summary>
    public int Set { get; private set; }

    /// <summary>The kept first coded weight, <c>xqd[0]</c>.</summary>
    public int Xqd0 { get; private set; }

    /// <summary>The kept second coded weight, <c>xqd[1]</c>.</summary>
    public int Xqd1 { get; private set; }

    /// <summary>The squared error of the kept filter against the source.</summary>
    public long Error { get; private set; }

    /// <summary>The bits the kept filter's parameters take against <c>reference</c>.</summary>
    public int Bits { get; private set; }

    /// <summary>
    ///     Chooses the filter of the unit in <paramref name="windows" />, whose source is <paramref name="source" />,
    ///     <paramref name="stride" /> samples a row, its parameters priced against <paramref name="reference" />.
    /// </summary>
    public void Search(Av1RestorationWindows windows, byte[] source, int stride, double lambda, ReadOnlySpan<int> reference)
    {
        Rent(windows);
        var bestCost = double.MaxValue;
        Span<int> scratchReference = stackalloc int[Av1RestorationCoder.SelfGuidedValues];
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
            var error = scaled / (2048.0 * 2048.0);
            reference.CopyTo(scratchReference);
            var bits = Av1RestorationCoder.WriteSelfGuided(null, set, xqd0, xqd1, scratchReference);
            var cost = error + (lambda * bits);
            if (cost >= bestCost)
                continue;
            bestCost = cost;
            Set = set;
            Xqd0 = xqd0;
            Xqd1 = xqd1;
            Bits = bits;
        }

        Error = Measure(windows, source, stride);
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

    // The kept filter applied as the decoder applies it, and its squared error against the source.
    private long Measure(Av1RestorationWindows windows, byte[] source, int stride)
    {
        var (w0, w1) = Av1SelfGuidedFilter.Weights(Set, Xqd0, Xqd1);
        var width = windows.Width;
        long error = 0;
        for (var stripe = 0; stripe < windows.Count; stripe++)
        {
            var rows = windows.Rows(stripe);
            var window = windows.Window(stripe);
            Av1SelfGuidedFilter.Passes(window, windows.Stride, width, rows, Set, _scratch);
            Av1SelfGuidedFilter.Project(window, windows.Stride, width, rows, Set, w0, w1,
                Av1SelfGuidedFilter.First(_scratch, width, rows), Av1SelfGuidedFilter.Second(_scratch, width, rows),
                _filtered, width);
            error += Av1WienerSearch.SquaredError(_filtered, width, rows, source, stride, windows.Left, windows.Top(stripe));
        }

        return error;
    }

    private void Rent(Av1RestorationWindows windows)
    {
        var length = Av1SelfGuidedFilter.ScratchLength(windows.Width, Av1RestorationPlane.StripeRows);
        if (_scratch.Length < length)
        {
            Release();
            _scratch = ArrayPool<int>.Shared.Rent(length);
        }

        if (_filtered.Length < windows.Width * Av1RestorationPlane.StripeRows)
        {
            if (_filtered.Length > 0)
                ArrayPool<byte>.Shared.Return(_filtered);
            _filtered = ArrayPool<byte>.Shared.Rent(windows.Width * Av1RestorationPlane.StripeRows);
        }
    }
}
