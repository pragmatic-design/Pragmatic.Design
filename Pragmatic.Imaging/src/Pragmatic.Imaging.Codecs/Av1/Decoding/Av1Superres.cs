// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The normative horizontal upscaling of a frame coded at a reduced width, libaom's <c>av1_upscale_normative_rows</c>
///     at 8 bits. Each tile column is upscaled with its own phase, carried over from the column before it; a sample left
///     of the picture or past its last decoded column repeats the one at the edge, as libaom's extended copy does.
/// </summary>
internal static class Av1Superres
{
    private const int ScaleSubpelBits = 14;
    private const int ScaleSubpelMask = (1 << ScaleSubpelBits) - 1;
    private const int ScaleExtraBits = ScaleSubpelBits - 6;
    private const int ScaleExtraOffset = 1 << (ScaleExtraBits - 1);

    /// <summary><c>av1_resize_filter_normative</c>: 64 phases of 8 taps.</summary>
    private static readonly short[] Filter =
    [
        0, 0, 0, 128, 0, 0, 0, 0, 0, 0, -1, 128, 2, -1, 0, 0,
        0, 1, -3, 127, 4, -2, 1, 0, 0, 1, -4, 127, 6, -3, 1, 0,
        0, 2, -6, 126, 8, -3, 1, 0, 0, 2, -7, 125, 11, -4, 1, 0,
        -1, 2, -8, 125, 13, -5, 2, 0, -1, 3, -9, 124, 15, -6, 2, 0,
        -1, 3, -10, 123, 18, -6, 2, -1, -1, 3, -11, 122, 20, -7, 3, -1,
        -1, 4, -12, 121, 22, -8, 3, -1, -1, 4, -13, 120, 25, -9, 3, -1,
        -1, 4, -14, 118, 28, -9, 3, -1, -1, 4, -15, 117, 30, -10, 4, -1,
        -1, 5, -16, 116, 32, -11, 4, -1, -1, 5, -16, 114, 35, -12, 4, -1,
        -1, 5, -17, 112, 38, -12, 4, -1, -1, 5, -18, 111, 40, -13, 5, -1,
        -1, 5, -18, 109, 43, -14, 5, -1, -1, 6, -19, 107, 45, -14, 5, -1,
        -1, 6, -19, 105, 48, -15, 5, -1, -1, 6, -19, 103, 51, -16, 5, -1,
        -1, 6, -20, 101, 53, -16, 6, -1, -1, 6, -20, 99, 56, -17, 6, -1,
        -1, 6, -20, 97, 58, -17, 6, -1, -1, 6, -20, 95, 61, -18, 6, -1,
        -2, 7, -20, 93, 64, -18, 6, -2, -2, 7, -20, 91, 66, -19, 6, -1,
        -2, 7, -20, 88, 69, -19, 6, -1, -2, 7, -20, 86, 71, -19, 6, -1,
        -2, 7, -20, 84, 74, -20, 7, -2, -2, 7, -20, 81, 76, -20, 7, -1,
        -2, 7, -20, 79, 79, -20, 7, -2, -1, 7, -20, 76, 81, -20, 7, -2,
        -2, 7, -20, 74, 84, -20, 7, -2, -1, 6, -19, 71, 86, -20, 7, -2,
        -1, 6, -19, 69, 88, -20, 7, -2, -1, 6, -19, 66, 91, -20, 7, -2,
        -2, 6, -18, 64, 93, -20, 7, -2, -1, 6, -18, 61, 95, -20, 6, -1,
        -1, 6, -17, 58, 97, -20, 6, -1, -1, 6, -17, 56, 99, -20, 6, -1,
        -1, 6, -16, 53, 101, -20, 6, -1, -1, 5, -16, 51, 103, -19, 6, -1,
        -1, 5, -15, 48, 105, -19, 6, -1, -1, 5, -14, 45, 107, -19, 6, -1,
        -1, 5, -14, 43, 109, -18, 5, -1, -1, 5, -13, 40, 111, -18, 5, -1,
        -1, 4, -12, 38, 112, -17, 5, -1, -1, 4, -12, 35, 114, -16, 5, -1,
        -1, 4, -11, 32, 116, -16, 5, -1, -1, 4, -10, 30, 117, -15, 4, -1,
        -1, 3, -9, 28, 118, -14, 4, -1, -1, 3, -9, 25, 120, -13, 4, -1,
        -1, 3, -8, 22, 121, -12, 4, -1, -1, 3, -7, 20, 122, -11, 3, -1,
        -1, 2, -6, 18, 123, -10, 3, -1, 0, 2, -6, 15, 124, -9, 3, -1,
        0, 2, -5, 13, 125, -8, 2, -1, 0, 1, -4, 11, 125, -7, 2, 0,
        0, 1, -3, 8, 126, -6, 2, 0, 0, 1, -3, 6, 127, -4, 1, 0,
        0, 1, -2, 4, 127, -3, 1, 0, 0, 0, -1, 2, 128, -1, 0, 0,
    ];

    /// <summary>The frame at its upscaled width; <paramref name="picture" /> itself when the frame is not scaled.</summary>
    public static Av1Frame Apply(Av1Frame picture, Av1SequenceHeader sequence, Av1FrameHeader frame)
    {
        if (!frame.SuperresScaled)
            return picture;
        var upscaled = new Av1Frame(frame.UpscaledWidth, frame.Height, picture.Planes, sequence.SubsamplingX,
            sequence.SubsamplingY, sequence.SuperblockSize);
        for (var plane = 0; plane < picture.Planes; plane++)
            UpscalePlane(picture, upscaled, plane, plane == 0 ? 0 : sequence.SubsamplingX, frame, sequence.SuperblockSize);
        return upscaled;
    }

    private static void UpscalePlane(Av1Frame source, Av1Frame destination, int plane, int ssx, Av1FrameHeader frame, int superblock)
    {
        var sourceWidth = source.Width[plane];
        var destinationWidth = destination.Width[plane];
        var step = ((sourceWidth << ScaleSubpelBits) + destinationWidth / 2) / destinationWidth;
        var error = destinationWidth * step - (sourceWidth << ScaleSubpelBits);
        var x0 = (-((destinationWidth - sourceWidth) << (ScaleSubpelBits - 1)) + destinationWidth / 2) / destinationWidth
                 + ScaleExtraOffset - error / 2;
        x0 &= ScaleSubpelMask;
        var miPerSuperblock = superblock >> 2;
        var miCols = frame.MiCols;
        // libaom upscales a copy of the frame as wide as its 8-aligned 4x4 units, so the columns decoded past the
        // picture's edge are read as they are, and only past those does the edge repeat.
        var lastColumn = (miCols << (2 - ssx)) - 1;
        var rows = source.Height[plane];
        var input = source.Samples[plane];
        var output = destination.Samples[plane];
        var inputStride = source.Stride[plane];
        var outputStride = destination.Stride[plane];

        for (var tile = 0; tile < frame.TileCols; tile++)
        {
            var miStart = frame.TileColStarts[tile] * miPerSuperblock;
            var miEnd = Math.Min(frame.TileColStarts[tile + 1] * miPerSuperblock, miCols);
            var downscaledX0 = miStart << (2 - ssx);
            var downscaledX1 = miEnd << (2 - ssx);
            var upscaledX0 = downscaledX0 * frame.SuperresDenominator / 8;
            var upscaledX1 = tile == frame.TileCols - 1 ? destinationWidth : downscaledX1 * frame.SuperresDenominator / 8;
            var width = upscaledX1 - upscaledX0;
            for (var y = 0; y < rows; y++)
            {
                var row = y * inputStride;
                var position = x0;
                for (var x = 0; x < width; x++)
                {
                    var origin = downscaledX0 - 4 + (position >> ScaleSubpelBits);
                    var taps = ((position & ScaleSubpelMask) >> ScaleExtraBits) * 8;
                    var sum = 0;
                    for (var k = 0; k < 8; k++)
                        sum += input[row + Math.Clamp(origin + k, 0, lastColumn)] * Filter[taps + k];
                    output[y * outputStride + upscaledX0 + x] = (byte)Math.Clamp((sum + 64) >> 7, 0, 255);
                    position += step;
                }
            }

            x0 += width * step - ((downscaledX1 - downscaledX0) << ScaleSubpelBits);
        }
    }
}
