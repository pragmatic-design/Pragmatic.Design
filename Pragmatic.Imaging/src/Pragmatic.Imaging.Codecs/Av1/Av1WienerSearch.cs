// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.Buffers;
using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     Chooses the Wiener filter of a loop restoration unit, the separable symmetric filter closest to the source in the
///     least-squares sense, as libaom's <c>wiener_decompose_sep_sym</c> finds it: the vertical and the horizontal taps are
///     solved in turn, each with the other held, then rounded to the 7 bits and the ranges they are coded in.
/// </summary>
/// <remarks>
///     libaom solves from the 7×7 window statistics of the unit; this solves each half from the unit's samples filtered by
///     the other half, the same minimum for a fraction of the work, and on each stripe's own window, as the decoder filters
///     it. A filter's taps sum to one, the centre carrying what the others leave, so each half has three free taps, two for
///     chroma, whose outer tap is zero.
/// </remarks>
internal sealed class Av1WienerSearch
{
    private const int Border = Av1RestorationPlane.Border;
    private const int Iterations = 4;
    private const int FilterBits = 7;

    private readonly double[] _vertical = new double[7];
    private readonly double[] _horizontal = new double[7];
    private readonly int[] _taps = new int[Av1RestorationCoder.WienerValues];
    private double[] _filteredRows = [];
    private int[] _scratch = [];
    private byte[] _filtered = [];

    /// <summary>The kept taps 0 to 2, vertical then horizontal, as the unit codes them.</summary>
    public ReadOnlySpan<int> Taps => _taps;

    /// <summary>The squared error of the kept filter against the source.</summary>
    public long Error { get; private set; }

    /// <summary>
    ///     Chooses the filter of the unit in <paramref name="windows" /> of <paramref name="plane" />, whose source is
    ///     <paramref name="source" />, <paramref name="stride" /> samples a row. The taps are solved for the error alone,
    ///     so they do not depend on the unit before; their bits are priced when the plane's units are chosen.
    /// </summary>
    public void Search(Av1RestorationWindows windows, int plane, byte[] source, int stride)
    {
        Reserve(windows.Width);
        var first = plane == 0 ? 0 : 1;
        // libaom's starting taps, WIENER_FILT_TAP0_MIDV to WIENER_FILT_TAP2_MIDV.
        Symmetric(_vertical, first == 0 ? 3 / 128.0 : 0, -7 / 128.0, 15 / 128.0);
        Symmetric(_horizontal, first == 0 ? 3 / 128.0 : 0, -7 / 128.0, 15 / 128.0);
        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            Solve(windows, source, stride, first, vertical: true);
            Solve(windows, source, stride, first, vertical: false);
        }

        for (var k = 0; k < 3; k++)
        {
            _taps[k] = Quantize(k, k < first ? 0 : _vertical[k]);
            _taps[3 + k] = Quantize(k, k < first ? 0 : _horizontal[k]);
        }

        Error = Measure(windows, source, stride);
    }

    /// <summary>The squared error of <paramref name="rows" /> rows of <paramref name="filtered" /> against the source block at <paramref name="left" />, <paramref name="top" />.</summary>
    public static long SquaredError(byte[] filtered, int width, int rows, byte[] source, int stride, int left, int top)
    {
        long error = 0;
        for (var y = 0; y < rows; y++)
        {
            var from = source.AsSpan(((top + y) * stride) + left, width);
            var to = filtered.AsSpan(y * width, width);
            for (var x = 0; x < width; x++)
            {
                var d = from[x] - to[x];
                error += d * d;
            }
        }

        return error;
    }

    /// <summary>Gives the scratch back to the pool.</summary>
    public void Release()
    {
        if (_filteredRows.Length > 0)
            ArrayPool<double>.Shared.Return(_filteredRows);
        if (_scratch.Length > 0)
            ArrayPool<int>.Shared.Return(_scratch);
        if (_filtered.Length > 0)
            ArrayPool<byte>.Shared.Return(_filtered);
        _filteredRows = [];
        _scratch = [];
        _filtered = [];
    }

    // One half of the filter solved with the other held: the unit filtered by the held half, then the normal equations
    // of the free taps k (each paired with 6 - k, the centre taking what they leave) against the source.
    // The sums are taken sample by sample in raster order, as the equations were first written: their order is kept so
    // the taps, and the file, stay what they were. The matrix is symmetric, each pair of entries summing the same products
    // in the same order, so one of each pair is summed and copied.
    private void Solve(Av1RestorationWindows windows, byte[] source, int stride, int first, bool vertical)
    {
        double n00 = 0, n01 = 0, n02 = 0, n11 = 0, n12 = 0, n22 = 0, r0 = 0, r1 = 0, r2 = 0;
        var width = windows.Width;
        var windowStride = windows.Stride;
        for (var stripe = 0; stripe < windows.Count; stripe++)
        {
            var rows = windows.Rows(stripe);
            // Solving the vertical taps holds the horizontal: every window row filtered across, its width the unit's.
            // Solving the horizontal holds the vertical: every output row filtered down, its width the window's.
            var filteredWidth = vertical ? width : windowStride;
            Filter(windows.Window(stripe), windowStride, vertical, vertical ? rows + (2 * Border) : rows, filteredWidth);

            // g(i) is the held half's output i taps from the first along the free direction.
            var step = vertical ? filteredWidth : 1;
            for (var y = 0; y < rows; y++)
            {
                var from = source.AsSpan(((windows.Top(stripe) + y) * stride) + windows.Left, width);
                var row = _filteredRows.AsSpan(y * filteredWidth);
                for (var x = 0; x < width; x++)
                {
                    var centre = row[x + (3 * step)];
                    var t = from[x] - centre;
                    var h0 = row[x] + row[x + (6 * step)] - (2 * centre);
                    var h1 = row[x + step] + row[x + (5 * step)] - (2 * centre);
                    var h2 = row[x + (2 * step)] + row[x + (4 * step)] - (2 * centre);
                    r0 += h0 * t;
                    r1 += h1 * t;
                    r2 += h2 * t;
                    n00 += h0 * h0;
                    n01 += h0 * h1;
                    n02 += h0 * h2;
                    n11 += h1 * h1;
                    n12 += h1 * h2;
                    n22 += h2 * h2;
                }
            }
        }

        // The equations of the taps before first are never read: they keep the zeros they started from.
        if (first > 0)
            n00 = n01 = n02 = r0 = 0;
        Span<double> normal = [n00, n01, n02, n01, n11, n12, n02, n12, n22];
        Span<double> right = [r0, r1, r2];
        Span<double> taps = stackalloc double[3];
        if (!Gauss(normal, right, first, taps))
            return;
        Symmetric(vertical ? _vertical : _horizontal, first == 0 ? taps[0] : 0, taps[1], taps[2]);
    }

    // The window filtered by the held half into _filteredRows: across each row, or down each column, its seven taps
    // summed in order from zero.
    private void Filter(ReadOnlySpan<byte> window, int windowStride, bool vertical, int filteredRows, int filteredWidth)
    {
        var held = vertical ? _horizontal : _vertical;
        double t0 = held[0], t1 = held[1], t2 = held[2], t3 = held[3], t4 = held[4], t5 = held[5], t6 = held[6];
        var step = vertical ? 1 : windowStride;
        for (var r = 0; r < filteredRows; r++)
        {
            var line = window[(r * windowStride)..];
            var target = _filteredRows.AsSpan(r * filteredWidth, filteredWidth);
            for (var x = 0; x < target.Length; x++)
            {
                double sum = 0;
                sum += t0 * line[x];
                sum += t1 * line[x + step];
                sum += t2 * line[x + (2 * step)];
                sum += t3 * line[x + (3 * step)];
                sum += t4 * line[x + (4 * step)];
                sum += t5 * line[x + (5 * step)];
                sum += t6 * line[x + (6 * step)];
                target[x] = sum;
            }
        }
    }

    // The free taps from their normal equations, by elimination with partial pivoting; false when they are singular.
    private static bool Gauss(Span<double> a, Span<double> b, int first, Span<double> x)
    {
        for (var col = first; col < 3; col++)
        {
            var pivot = col;
            for (var row = col + 1; row < 3; row++)
            {
                if (Math.Abs(a[(row * 3) + col]) > Math.Abs(a[(pivot * 3) + col]))
                    pivot = row;
            }

            if (Math.Abs(a[(pivot * 3) + col]) < 1e-9)
                return false;
            if (pivot != col)
            {
                for (var k = first; k < 3; k++)
                    (a[(col * 3) + k], a[(pivot * 3) + k]) = (a[(pivot * 3) + k], a[(col * 3) + k]);
                (b[col], b[pivot]) = (b[pivot], b[col]);
            }

            for (var row = col + 1; row < 3; row++)
            {
                var factor = a[(row * 3) + col] / a[(col * 3) + col];
                for (var k = col; k < 3; k++)
                    a[(row * 3) + k] -= factor * a[(col * 3) + k];
                b[row] -= factor * b[col];
            }
        }

        for (var row = 2; row >= first; row--)
        {
            var sum = b[row];
            for (var k = row + 1; k < 3; k++)
                sum -= a[(row * 3) + k] * x[k];
            x[row] = sum / a[(row * 3) + row];
        }

        return true;
    }

    private static void Symmetric(double[] taps, double t0, double t1, double t2)
    {
        taps[0] = taps[6] = t0;
        taps[1] = taps[5] = t1;
        taps[2] = taps[4] = t2;
        taps[3] = 1 - (2 * (t0 + t1 + t2));
    }

    // A tap at 7 bits, inside the range it is coded in: [-5, 10], [-23, 8] and [-17, 46].
    private static int Quantize(int k, double tap)
    {
        var value = (int)Math.Round(tap * (1 << FilterBits));
        return k switch
        {
            0 => Math.Clamp(value, -5, 10),
            1 => Math.Clamp(value, -23, 8),
            _ => Math.Clamp(value, -17, 46),
        };
    }

    // The kept taps applied as the decoder applies them, and their squared error against the source.
    private long Measure(Av1RestorationWindows windows, byte[] source, int stride)
    {
        long error = 0;
        for (var stripe = 0; stripe < windows.Count; stripe++)
        {
            var rows = windows.Rows(stripe);
            Av1WienerFilter.Filter(windows.Window(stripe), windows.Stride, windows.Width, rows, _taps, _filtered, windows.Width, _scratch);
            error += SquaredError(_filtered, windows.Width, rows, source, stride, windows.Left, windows.Top(stripe));
        }

        return error;
    }

    /// <summary>Takes from the pool, on the calling thread, the scratch for units up to <paramref name="width" /> columns.</summary>
    public void Reserve(int width)
    {
        var rows = Av1RestorationPlane.StripeRows + (2 * Border);
        var filteredLength = rows * (width + (2 * Border));
        var scratchLength = Av1WienerFilter.ScratchLength(width, Av1RestorationPlane.StripeRows);
        var filteredSamples = width * Av1RestorationPlane.StripeRows;
        if (_filteredRows.Length >= filteredLength && _scratch.Length >= scratchLength && _filtered.Length >= filteredSamples)
            return;
        Release();
        _filteredRows = ArrayPool<double>.Shared.Rent(filteredLength);
        _scratch = ArrayPool<int>.Shared.Rent(scratchLength);
        _filtered = ArrayPool<byte>.Shared.Rent(filteredSamples);
    }
}
