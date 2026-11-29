using System.Runtime.InteropServices;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     Converts pixels described by an RGB matrix/TRC profile to sRGB, in place, with the relative colorimetric intent:
///     each channel through the profile's tone curve, the three through the profile's colorants to XYZ (D50) and from
///     there through sRGB's (<see cref="SrgbSpace" />) to linear sRGB, then sRGB's tone curve. For a matrix/TRC profile
///     perceptual and relative colorimetric are the same transform, the one LittleCMS gives for both.
/// </summary>
/// <remarks>
///     A profile that is sRGB in all but name leaves an 8-bit image as it is: the conversion is tried on a sample of
///     colours first, and when every one comes back unchanged nothing is converted. Most photographs carry such a profile.
/// </remarks>
public static class SrgbConversion
{
    private const int OutputSteps = 65536;

    // sRGB's tone curve over the linear range, the same for every profile: built once, on the first conversion.
    private static readonly Lazy<byte[]> Output8 = new(() => OutputTable(255, v => (byte)v));
    private static readonly Lazy<ushort[]> Output16 = new(() => OutputTable(65535, v => (ushort)v));

    /// <summary>
    ///     Converts <paramref name="image" /> from <paramref name="profile" /> to sRGB. A grey profile converts through its
    ///     tone curve (<see cref="SrgbGreyConversion" />), an RGB profile with a lookup table through the table
    ///     (<see cref="SrgbLutConversion" />), before any matrix/TRC model it also has, as LittleCMS does. Returns false, the
    ///     pixels untouched, when the profile has none of the three (CMYK), when the image is grey and the profile RGB, or
    ///     when a matrix/TRC profile is sRGB to 8 bits.
    /// </summary>
    public static bool Convert(PixelBuffer image, IccProfile profile)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.GrayTrc is { } grey)
            return SrgbGreyConversion.Convert(image, grey);
        if (profile.DeviceToPcs is { } lut)
            return !image.Format.IsGray() && SrgbLutConversion.Convert(image, lut);
        if (profile.MatrixShaper is not { } shaper || image.Format.IsGray())
            return false;

        var matrix = Matrix3.Multiply(SrgbSpace.FromXyz, ToDouble(shaper.ToXyz()));
        var m = Array.ConvertAll(matrix, v => (float)v);
        IccCurve[] curves = [shaper.Red, shaper.Green, shaper.Blue];
        var channels = image.Format.Channels();
        switch (image.Format.BitsPerChannel())
        {
            case 8:
            {
                var input = InputTables(curves, 256);
                var output = Output8.Value;
                if (IsIdentity(input, m, output))
                    return false;
                for (var y = 0; y < image.Height; y++)
                    Convert8(image.Row(y), channels, input, m, output);
                return true;
            }
            case 16:
            {
                var input = InputTables(curves, 65536);
                var output = Output16.Value;
                for (var y = 0; y < image.Height; y++)
                    Convert16(MemoryMarshal.Cast<byte, ushort>(image.Row(y)), channels, input, m, output);
                return true;
            }
            default:
                for (var y = 0; y < image.Height; y++)
                    ConvertFloat(MemoryMarshal.Cast<byte, float>(image.Row(y)), channels, curves, m);
                return true;
        }
    }

    private static T[] OutputTable<T>(int top, Func<int, T> cast)
    {
        var table = new T[OutputSteps];
        for (var i = 0; i < OutputSteps; i++)
            table[i] = cast((int)Math.Round(SrgbSpace.Encode(i / (OutputSteps - 1.0)) * top, MidpointRounding.AwayFromZero));
        return table;
    }

    private static double[] ToDouble(float[] values) => Array.ConvertAll(values, v => (double)v);

    // Each channel's curve sampled at every level of the depth.
    private static float[][] InputTables(IccCurve[] curves, int levels)
    {
        var tables = new float[3][];
        for (var c = 0; c < 3; c++)
        {
            tables[c] = new float[levels];
            for (var v = 0; v < levels; v++)
                tables[c][v] = curves[c].Evaluate(v / (levels - 1f));
        }

        return tables;
    }

    private static int Index(float linear) => (int)(Math.Clamp(linear, 0f, 1f) * (OutputSteps - 1) + 0.5f);

    private static void Convert8(Span<byte> row, int channels, float[][] input, float[] m, byte[] output)
    {
        var (red, green, blue) = (input[0], input[1], input[2]);
        for (var i = 0; i + 2 < row.Length; i += channels)
        {
            var r = red[row[i]];
            var g = green[row[i + 1]];
            var b = blue[row[i + 2]];
            row[i] = output[Index(m[0] * r + m[1] * g + m[2] * b)];
            row[i + 1] = output[Index(m[3] * r + m[4] * g + m[5] * b)];
            row[i + 2] = output[Index(m[6] * r + m[7] * g + m[8] * b)];
        }
    }

    private static void Convert16(Span<ushort> row, int channels, float[][] input, float[] m, ushort[] output)
    {
        var (red, green, blue) = (input[0], input[1], input[2]);
        for (var i = 0; i + 2 < row.Length; i += channels)
        {
            var r = red[row[i]];
            var g = green[row[i + 1]];
            var b = blue[row[i + 2]];
            row[i] = output[Index(m[0] * r + m[1] * g + m[2] * b)];
            row[i + 1] = output[Index(m[3] * r + m[4] * g + m[5] * b)];
            row[i + 2] = output[Index(m[6] * r + m[7] * g + m[8] * b)];
        }
    }

    private static void ConvertFloat(Span<float> row, int channels, IccCurve[] curves, float[] m)
    {
        for (var i = 0; i + 2 < row.Length; i += channels)
        {
            var r = curves[0].Evaluate(row[i]);
            var g = curves[1].Evaluate(row[i + 1]);
            var b = curves[2].Evaluate(row[i + 2]);
            row[i] = (float)SrgbSpace.Encode(m[0] * r + m[1] * g + m[2] * b);
            row[i + 1] = (float)SrgbSpace.Encode(m[3] * r + m[4] * g + m[5] * b);
            row[i + 2] = (float)SrgbSpace.Encode(m[6] * r + m[7] * g + m[8] * b);
        }
    }

    // Whether the 8-bit conversion gives back every colour of a 9-level cube and every level of each channel's ramp.
    private static bool IsIdentity(float[][] input, float[] m, byte[] output)
    {
        var pixel = new byte[3];
        byte[] levels = [0, 32, 64, 96, 128, 160, 192, 224, 255];
        foreach (var r in levels)
        {
            foreach (var g in levels)
            {
                foreach (var b in levels)
                {
                    if (!Unchanged(r, g, b))
                        return false;
                }
            }
        }

        for (var v = 0; v < 256; v++)
        {
            if (!Unchanged((byte)v, 0, 0) || !Unchanged(0, (byte)v, 0) || !Unchanged(0, 0, (byte)v) || !Unchanged((byte)v, (byte)v, (byte)v))
                return false;
        }

        return true;

        bool Unchanged(byte r, byte g, byte b)
        {
            pixel[0] = r;
            pixel[1] = g;
            pixel[2] = b;
            Convert8(pixel, 3, input, m, output);
            return pixel[0] == r && pixel[1] == g && pixel[2] == b;
        }
    }
}
