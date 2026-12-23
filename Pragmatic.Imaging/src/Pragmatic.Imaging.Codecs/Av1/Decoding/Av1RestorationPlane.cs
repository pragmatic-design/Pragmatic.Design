// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     One plane as loop restoration reads it, libaom's <c>av1_loop_restoration_filter_unit</c>: a unit is filtered one
///     64-row stripe at a time, the first stripe 8 rows shorter, each with 3 rows of context above and below that inside the
///     plane come from the deblocked plane, two rows stretched to three; at the plane's top and bottom, and left and right
///     everywhere, the edge sample repeats. The decoder restores with it (<see cref="Av1LoopRestoration" />); the encoder
///     reads the same stripes to choose the filters it signals.
/// </summary>
/// <param name="samples">The plane as CDEF left it.</param>
/// <param name="deblocked">The plane as the loop filter left it, the source of the context between stripes.</param>
/// <param name="stride">The row length of both.</param>
/// <param name="width">The plane's width, past which the edge sample repeats.</param>
/// <param name="height">The plane's height.</param>
/// <param name="ssy">The plane's vertical subsampling, which halves the stripes.</param>
internal readonly struct Av1RestorationPlane(byte[] samples, byte[] deblocked, int stride, int width, int height, int ssy)
{
    /// <summary>The rows of context a stripe has on each side, and the columns on each side of a unit.</summary>
    public const int Border = 3;

    /// <summary>A stripe's rows, before subsampling.</summary>
    public const int StripeRows = 64;

    private const int StripeOffset = 8;

    /// <summary><c>RESTORE_WIENER</c>.</summary>
    public const int Wiener = 1;

    /// <summary><c>RESTORE_SGRPROJ</c>.</summary>
    public const int SelfGuided = 2;

    private readonly int _stripeHeight = StripeRows >> ssy;
    private readonly int _stripeOffset = StripeOffset >> ssy;

    /// <summary>The plane's width.</summary>
    public int Width => width;

    /// <summary>The plane's height.</summary>
    public int Height => height;

    /// <summary><c>count_units_in_frame</c>: units across <paramref name="size" /> samples, the last up to half a unit larger.</summary>
    public static int Units(int unitSize, int size) => Math.Max((size + (unitSize >> 1)) / unitSize, 1);

    /// <summary>
    ///     The rows unit row <paramref name="unitRow" /> filters, <c>av1_foreach_rest_unit_in_plane</c>: units start
    ///     <c>8 &gt;&gt; ssy</c> rows above their nominal place, except the first, and the last ends at the plane's bottom.
    /// </summary>
    public (int Top, int Bottom) UnitRows(int unitSize, int unitRow, int unitRows)
    {
        var y0 = unitRow * unitSize;
        var h = unitRow == unitRows - 1 ? height - y0 : unitSize;
        var top = Math.Max(0, y0 - _stripeOffset);
        var bottom = y0 + h < height ? y0 + h - _stripeOffset : y0 + h;
        return (top, bottom);
    }

    /// <summary>The columns unit column <paramref name="unitCol" /> covers: the last one ends at the plane's right edge.</summary>
    public (int Left, int Width) UnitColumns(int unitSize, int unitCol, int unitCols)
    {
        var x0 = unitCol * unitSize;
        return (x0, unitCol == unitCols - 1 ? width - x0 : unitSize);
    }

    /// <summary>
    ///     The stripe that starts at row <paramref name="y" /> of a unit that ends at <paramref name="bottom" />: its rows,
    ///     and the rows a stripe there has when no unit cuts it, which tells whether it ends at the plane's bottom.
    /// </summary>
    public int StripeAt(int y, int bottom, out int nominal)
    {
        var stripe = (y + _stripeOffset) / _stripeHeight;
        nominal = _stripeHeight - (stripe == 0 ? _stripeOffset : 0);
        return Math.Min(nominal, bottom - y);
    }

    /// <summary>
    ///     The stripe with its context, <c>setup_processing_stripe_boundary</c>: above an inner stripe the deblocked rows
    ///     <c>top - 2, top - 2, top - 1</c>, below it <c>end, end + 1, end + 1</c>, the second clamped to the plane.
    /// </summary>
    public void FillWindow(Span<byte> window, int windowStride, int left, int top, int rows, int nominal)
    {
        var end = top + rows;
        var firstInPlane = top == 0;
        var lastInPlane = top + nominal >= height;
        for (var r = 0; r < rows + (2 * Border); r++)
        {
            var y = top - Border + r;
            var source = samples;
            int sourceRow;
            if (y < top)
            {
                sourceRow = firstInPlane ? 0 : Math.Max(y, top - 2);
                if (!firstInPlane)
                    source = deblocked;
            }
            else if (y >= end)
            {
                if (lastInPlane)
                {
                    sourceRow = height - 1;
                }
                else
                {
                    sourceRow = Math.Min(Math.Min(y, end + 1), height - 1);
                    source = deblocked;
                }
            }
            else
            {
                sourceRow = y;
            }

            var rowStart = sourceRow * stride;
            // The columns inside the plane in one copy, the edge sample repeated past either side.
            var line = window.Slice(r * windowStride, windowStride);
            var first = left - Border;
            var from = Math.Max(first, 0);
            var to = Math.Min(first + windowStride, width);
            line[..(from - first)].Fill(source[rowStart]);
            source.AsSpan(rowStart + from, to - from).CopyTo(line[(from - first)..]);
            line[(to - first)..].Fill(source[rowStart + width - 1]);
        }
    }

    /// <summary>
    ///     Filters the unit's rows <paramref name="top" /> to <paramref name="bottom" /> and its <paramref name="columns" />
    ///     from <paramref name="left" /> into <paramref name="destination" />, a stripe at a time.
    ///     <paramref name="window" /> and <paramref name="scratch" /> hold a stripe and the filter's work.
    /// </summary>
    public void RestoreUnit(
        byte[] destination, int destinationStride, int left, int columns, int top, int bottom, int type,
        ReadOnlySpan<int> coefficients, Span<byte> window, Span<int> scratch)
    {
        var windowStride = columns + (2 * Border);
        for (var y = top; y < bottom;)
        {
            var rows = StripeAt(y, bottom, out var nominal);
            var context = window[..(windowStride * (rows + (2 * Border)))];
            FillWindow(context, windowStride, left, y, rows, nominal);
            var output = destination.AsSpan((y * destinationStride) + left);
            if (type == Wiener)
                Av1WienerFilter.Filter(context, windowStride, columns, rows, coefficients, output, destinationStride, scratch);
            else if (type == SelfGuided)
                Av1SelfGuidedFilter.Filter(context, windowStride, columns, rows, coefficients, output, destinationStride, scratch);
            y += rows;
        }
    }
}
