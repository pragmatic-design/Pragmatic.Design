// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     Loop restoration at 8 bits, libaom's <c>av1_loop_restoration_filter_frame</c>: each plane's units, each filtered
///     one stripe at a time (<see cref="Av1RestorationPlane" />). Every unit reads the frame as CDEF and superres left it,
///     and none reads another unit's output.
/// </summary>
internal static class Av1LoopRestoration
{
    private const int Border = Av1RestorationPlane.Border;
    private const int StripeHeight = Av1RestorationPlane.StripeRows;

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
        var window = ArrayPool<byte>.Shared.Rent((widest + (2 * Border)) * (StripeHeight + (2 * Border)));
        var scratch = ArrayPool<int>.Shared.Rent(Math.Max(Av1WienerFilter.ScratchLength(widest, StripeHeight),
            Av1SelfGuidedFilter.ScratchLength(widest, StripeHeight)));
        var restored = picture.Clone();
        for (var plane = 0; plane < picture.Planes; plane++)
        {
            if (frame.RestorationType[plane] == 0 || units[plane] is null)
                continue;
            var ssy = plane == 0 ? 0 : sequence.SubsamplingY;
            var source = new Av1RestorationPlane(
                picture.Samples[plane], deblocked.Samples[plane], picture.Stride[plane], picture.Width[plane],
                picture.Height[plane], ssy);
            Restore(source, restored.Samples[plane], restored.Stride[plane], frame.RestorationUnitSize[plane], units[plane]!,
                window, scratch);
        }

        ArrayPool<byte>.Shared.Return(window);
        ArrayPool<int>.Shared.Return(scratch);
        return restored;
    }

    /// <summary><c>foreach_rest_unit_in_plane</c>: the unit grid, the last row and column up to half a unit larger.</summary>
    private static void Restore(
        Av1RestorationPlane source, byte[] destination, int stride, int unitSize, int[] units, byte[] window, int[] scratch)
    {
        var unitRows = Av1RestorationPlane.Units(unitSize, source.Height);
        var unitCols = Av1RestorationPlane.Units(unitSize, source.Width);
        for (var row = 0; row < unitRows; row++)
        {
            var (top, bottom) = source.UnitRows(unitSize, row, unitRows);
            for (var column = 0; column < unitCols; column++)
            {
                var unit = units.AsSpan(((row * unitCols) + column) * Av1TileDecoder.RestorationUnitValues,
                    Av1TileDecoder.RestorationUnitValues);
                if (unit[0] == 0)
                    continue;
                var (left, width) = source.UnitColumns(unitSize, column, unitCols);
                source.RestoreUnit(destination, stride, left, width, top, bottom, unit[0], unit[1..], window, scratch);
            }
        }
    }
}
