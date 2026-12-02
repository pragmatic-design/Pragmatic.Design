using System.Runtime.InteropServices;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     Converts pixels described by a LUT-based RGB profile to sRGB, in place. At 8 and 16 bits the whole transform, the
///     profile's stages to XYZ and sRGB's matrix and curve after them, is sampled once on a 33-point grid of device colours
///     and each pixel is read from that grid by tetrahedral interpolation, on 16-bit words where LittleCMS uses them:
///     LittleCMS's resampling of an 8-bit transform (<c>OptimizeByResampling</c>), chosen so that a colour falling half a
///     level between two values rounds the way LittleCMS rounds it (#984). Float pixels go through the stages themselves.
/// </summary>
/// <remarks>
///     <para>
///         The references are LittleCMS with <c>FORCE_CLUT</c>, this resampling. By default LittleCMS sometimes takes
///         another optimiser for a LUT profile (<c>OptimizeByComputingLinearization</c>: curves from a grey ramp, then a
///         table), which differs from the resampling by a level here and there and is no closer to the profile's exact
///         stages; by the owner's decision this engine does not copy it (#984).
///     </para>
///     <para>
///         The grid is an approximation, LittleCMS's as much as this engine's: on colours far outside sRGB's gamut it can
///         be several levels from the profile's exact stages, which the float path follows.
///     </para>
/// </remarks>
internal static class SrgbLutConversion
{
    private const int GridPoints = 33;

    /// <param name="image">The pixels, converted in place.</param>
    /// <param name="lut">The profile's table for the intent.</param>
    /// <param name="adjustment">The intent's adjustment of the connection space, applied to XYZ before sRGB's matrix.</param>
    public static bool Convert(PixelBuffer image, IccLut lut, PcsAdjustment adjustment)
    {
        var channels = image.Format.Channels();
        switch (image.Format.BitsPerChannel())
        {
            case 8:
            {
                var link = DeviceLink(lut, adjustment);
                Span<float> rgb = stackalloc float[3];
                for (var y = 0; y < image.Height; y++)
                {
                    var row = image.Row(y);
                    for (var i = 0; i + 2 < row.Length; i += channels)
                    {
                        link.Evaluate(row[i] / 255f, row[i + 1] / 255f, row[i + 2] / 255f, rgb);
                        // The word, then LittleCMS's FROM_16_TO_8: round(word / 257).
                        for (var c = 0; c < 3; c++)
                            row[i + c] = (byte)((Word(rgb[c]) * 65281u + 8388608u) >> 24);
                    }
                }

                return true;
            }
            case 16:
            {
                var link = DeviceLink(lut, adjustment);
                Span<float> rgb = stackalloc float[3];
                for (var y = 0; y < image.Height; y++)
                {
                    var row = MemoryMarshal.Cast<byte, ushort>(image.Row(y));
                    for (var i = 0; i + 2 < row.Length; i += channels)
                    {
                        link.Evaluate(row[i] / 65535f, row[i + 1] / 65535f, row[i + 2] / 65535f, rgb);
                        for (var c = 0; c < 3; c++)
                            row[i + c] = (ushort)Word(rgb[c]);
                    }
                }

                return true;
            }
            default:
            {
                Span<double> xyz = stackalloc double[3];
                Span<float> rgb = stackalloc float[3];
                for (var y = 0; y < image.Height; y++)
                {
                    var row = MemoryMarshal.Cast<byte, float>(image.Row(y));
                    for (var i = 0; i + 2 < row.Length; i += channels)
                    {
                        lut.Evaluate(row[i], row[i + 1], row[i + 2], xyz);
                        adjustment.Apply(xyz);
                        ToSrgb(xyz, rgb);
                        rgb.CopyTo(row.Slice(i, 3));
                    }
                }

                return true;
            }
        }
    }

    // The encoded sRGB of every point of a GridPoints-cube of device colours, on 16-bit words as LittleCMS samples it:
    // each node's device value a word, the profile's stages rounded where LittleCMS rounds them, the result a word.
    private static IccLutTable DeviceLink(IccLut lut, PcsAdjustment adjustment)
    {
        var values = new float[GridPoints * GridPoints * GridPoints * 3];
        var nodes = new float[GridPoints];
        for (var i = 0; i < GridPoints; i++)
            nodes[i] = MathF.Floor(i * 65535f / (GridPoints - 1) + 0.5f) / 65535f;
        Span<double> xyz = stackalloc double[3];
        Span<float> rgb = stackalloc float[3];
        var at = 0;
        for (var r = 0; r < GridPoints; r++)
        {
            for (var g = 0; g < GridPoints; g++)
            {
                for (var b = 0; b < GridPoints; b++)
                {
                    lut.Evaluate(nodes[r], nodes[g], nodes[b], xyz, onWords: true);
                    adjustment.Apply(xyz);
                    ToSrgb(xyz, rgb);
                    for (var c = 0; c < 3; c++)
                        values[at + c] = Word(rgb[c]) / 65535f;
                    at += 3;
                }
            }
        }

        return new IccLutTable([GridPoints, GridPoints, GridPoints], values);
    }

    // The 16-bit word LittleCMS saturates a value to: half a word and down.
    internal static uint Word(float value) => (uint)MathF.Floor(Math.Clamp(value, 0f, 1f) * 65535f + 0.5f);

    internal static void ToSrgb(ReadOnlySpan<double> xyz, Span<float> rgb)
    {
        var m = SrgbSpace.FromXyz;
        for (var c = 0; c < 3; c++)
            rgb[c] = (float)SrgbSpace.Encode(m[c * 3] * xyz[0] + m[c * 3 + 1] * xyz[1] + m[c * 3 + 2] * xyz[2]);
    }
}
