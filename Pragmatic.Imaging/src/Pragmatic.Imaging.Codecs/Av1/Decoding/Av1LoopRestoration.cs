// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     Loop restoration at 8 bits, libaom's <c>av1_loop_restoration_filter_frame</c>. Each restoration unit is filtered one
///     64-row stripe at a time, the first stripe 8 rows shorter. Inside the frame a stripe's 3 rows of context above and
///     below come from the deblocked frame, two rows stretched to three; at the frame's top and bottom, and left and right
///     everywhere, the edge sample repeats. Every unit reads the frame as CDEF and superres left it, and none reads another
///     unit's output.
/// </summary>
internal static class Av1LoopRestoration
{
    private const int StripeHeight = 64;
    private const int StripeOffset = 8;
    private const int Border = 3;
    private const int Wiener = 1;
    private const int SelfGuided = 2;

    /// <summary>
    ///     The restored frame; <paramref name="picture" /> itself when no plane is restored. <paramref name="deblocked" /> is
    ///     the deblocked frame at the upscaled width, the source of the context between stripes.
    /// </summary>
    public static Av1Frame Apply(Av1Frame picture, Av1Frame deblocked, Av1SequenceHeader sequence, Av1FrameHeader frame,
        int[]?[] units)
    {
        // A unit is at most one and a half units wide, and a stripe at most StripeHeight rows high.
        var widest = 0;
        for (var plane = 0; plane < picture.Planes; plane++)
        {
            if (frame.RestorationType[plane] != 0 && units[plane] is not null)
                widest = Math.Max(widest, Math.Min(frame.RestorationUnitSize[plane] * 3 / 2, picture.Width[plane]));
        }

        if (widest == 0)
            return picture;
        var window = ArrayPool<byte>.Shared.Rent((widest + 2 * Border) * (StripeHeight + 2 * Border));
        var scratch = ArrayPool<int>.Shared.Rent(Math.Max(Av1WienerFilter.ScratchLength(widest, StripeHeight),
            Av1SelfGuidedFilter.ScratchLength(widest, StripeHeight)));
        var restored = picture.Clone();
        for (var plane = 0; plane < picture.Planes; plane++)
        {
            if (frame.RestorationType[plane] == 0 || units[plane] is null)
                continue;
            var ssy = plane == 0 ? 0 : sequence.SubsamplingY;
            var plan = new Plane(picture, deblocked, plane, ssy, window, scratch);
            plan.Restore(restored, frame.RestorationUnitSize[plane], units[plane]!);
        }

        ArrayPool<byte>.Shared.Return(window);
        ArrayPool<int>.Shared.Return(scratch);
        return restored;
    }

    /// <summary>One plane: where each row of a stripe's window comes from, and the buffers every stripe reuses.</summary>
    private readonly struct Plane(Av1Frame picture, Av1Frame deblocked, int plane, int ssy, byte[] window, int[] scratch)
    {
        private readonly int _width = picture.Width[plane];
        private readonly int _height = picture.Height[plane];
        private readonly int _stripeHeight = StripeHeight >> ssy;
        private readonly int _stripeOffset = StripeOffset >> ssy;

        /// <summary><c>foreach_rest_unit_in_plane</c>: the unit grid, the last row and column up to half a unit larger.</summary>
        public void Restore(Av1Frame restored, int unitSize, int[] units)
        {
            var horizontalUnits = Math.Max((_width + (unitSize >> 1)) / unitSize, 1);
            var extended = unitSize * 3 / 2;
            var row = 0;
            for (var y0 = 0; y0 < _height; row++)
            {
                var h = _height - y0 < extended ? _height - y0 : unitSize;
                var top = Math.Max(0, y0 - _stripeOffset);
                var bottom = y0 + h < _height ? y0 + h - _stripeOffset : y0 + h;
                var column = 0;
                for (var x0 = 0; x0 < _width; column++)
                {
                    var w = _width - x0 < extended ? _width - x0 : unitSize;
                    var unit = units.AsSpan((row * horizontalUnits + column) * Av1TileDecoder.RestorationUnitValues,
                        Av1TileDecoder.RestorationUnitValues);
                    if (unit[0] != 0)
                        RestoreUnit(restored, x0, w, top, bottom, unit[0], unit[1..]);
                    x0 += w;
                }

                y0 += h;
            }
        }

        /// <summary><c>av1_loop_restoration_filter_unit</c>: the unit's stripes, one after another.</summary>
        private void RestoreUnit(Av1Frame restored, int left, int width, int top, int bottom, int type, ReadOnlySpan<int> coefficients)
        {
            var windowStride = width + 2 * Border;
            var stride = restored.Stride[plane];
            for (var y = top; y < bottom;)
            {
                var stripe = (y + _stripeOffset) / _stripeHeight;
                var nominal = _stripeHeight - (stripe == 0 ? _stripeOffset : 0);
                var height = Math.Min(nominal, bottom - y);
                var context = window.AsSpan(0, windowStride * (height + 2 * Border));
                FillWindow(context, windowStride, left, width, y, height, nominal);
                var destination = restored.Samples[plane].AsSpan(y * stride + left);
                if (type == Wiener)
                    Av1WienerFilter.Filter(context, windowStride, width, height, coefficients, destination, stride, scratch);
                else if (type == SelfGuided)
                    Av1SelfGuidedFilter.Filter(context, windowStride, width, height, coefficients, destination, stride, scratch);
                y += height;
            }
        }

        /// <summary>
        ///     The stripe with its context, <c>setup_processing_stripe_boundary</c>: above an inner stripe the deblocked rows
        ///     <c>top - 2, top - 2, top - 1</c>, below it <c>end, end + 1, end + 1</c>, the second clamped to the plane.
        /// </summary>
        private void FillWindow(Span<byte> window, int windowStride, int left, int width, int top, int height, int nominal)
        {
            var end = top + height;
            var firstInPlane = top == 0;
            var lastInPlane = top + nominal >= _height;
            for (var r = 0; r < height + 2 * Border; r++)
            {
                var y = top - Border + r;
                Av1Frame source = picture;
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
                        sourceRow = _height - 1;
                    }
                    else
                    {
                        sourceRow = Math.Min(Math.Min(y, end + 1), _height - 1);
                        source = deblocked;
                    }
                }
                else
                {
                    sourceRow = y;
                }

                var samples = source.Samples[plane];
                var rowStart = sourceRow * source.Stride[plane];
                // The columns inside the plane in one copy, the edge sample repeated past either side.
                var line = window.Slice(r * windowStride, windowStride);
                var first = left - Border;
                var from = Math.Max(first, 0);
                var to = Math.Min(first + windowStride, _width);
                line[..(from - first)].Fill(samples[rowStart]);
                samples.AsSpan(rowStart + from, to - from).CopyTo(line[(from - first)..]);
                line[(to - first)..].Fill(samples[rowStart + _width - 1]);
            }
        }
    }
}
