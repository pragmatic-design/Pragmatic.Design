using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Pragmatic.Imaging.Codecs.Transforms;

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
    ///     pixels untouched, when the profile has none of the three, when it is a CMYK profile (whose inks these pixels are
    ///     not: <see cref="SrgbCmykConversion" />), when the image is grey and the profile RGB, or when a matrix/TRC profile
    ///     is sRGB to 8 bits.
    /// </summary>
    /// <param name="image">The pixels, converted in place.</param>
    /// <param name="profile">The profile they are in.</param>
    /// <param name="intent">
    ///     Which of the profile's tables to use, and how to treat its white: relative colorimetric (the default) maps the
    ///     source's white to sRGB's, absolute keeps it. For a matrix/TRC profile the perceptual and saturation intents are
    ///     the relative one, as their tables are the same transform.
    /// </param>
    /// <param name="blackPointCompensation">
    ///     With the relative intent, map the source's black point to sRGB's black instead of clipping or lifting the
    ///     shadows. LittleCMS applies it to the perceptual and saturation intents toward sRGB whatever this says, and so
    ///     does this engine; the absolute intent ignores it.
    /// </param>
    public static bool Convert(PixelBuffer image, IccProfile profile, IccRenderingIntent intent = IccRenderingIntent.RelativeColorimetric,
        bool blackPointCompensation = false)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(profile);
        if (!Enum.IsDefined(intent))
            throw new ArgumentOutOfRangeException(nameof(intent), intent, "Not a rendering intent.");
        var adjustment = IccIntentAdjustment.For(profile, intent, blackPointCompensation);
        if (profile.GrayTrc is { } grey)
            return SrgbGreyConversion.Convert(image, grey, adjustment);
        if (profile.Table(intent) is { } lut)
            return lut.Inputs == 3 && !image.Format.IsGray() && SrgbLutConversion.Convert(image, lut, adjustment);
        if (profile.MatrixShaper is not { } shaper || image.Format.IsGray())
            return false;

        // The identity, the default, composes nothing and allocates nothing more than the conversion did without intents,
        // and its loops add no offset: NoShift compiles to nothing.
        IccCurve[] curves = [shaper.Red, shaper.Green, shaper.Blue];
        if (adjustment.IsIdentity)
            return ConvertMatrix(image, Single(Matrix3.Multiply(SrgbSpace.FromXyz, ToDouble(shaper.ToXyz()))), curves, default(NoShift));
        var (toSrgb, offset) = adjustment.ThenToSrgb();
        return ConvertMatrix(image, Single(Matrix3.Multiply(toSrgb, ToDouble(shaper.ToXyz()))), curves,
            new Shift((float)offset[0], (float)offset[1], (float)offset[2]));
    }

    /// <summary>
    ///     Whether <see cref="TryConvertRgba8Rows" /> converts this profile: one <see cref="Convert" /> takes through its matrix/TRC model,
    ///     not through a grey curve or a table.
    /// </summary>
    internal static bool ConvertsRgba8Rows(IccProfile profile, IccRenderingIntent intent) =>
        profile.GrayTrc is null && profile.Table(intent) is null && profile.MatrixShaper is not null;

    /// <summary>
    ///     The conversion <see cref="Convert" /> makes of 8-bit RGBA through a matrix/TRC profile, prepared once and applied to rows as
    ///     they pass on their way to <paramref name="next" />: the same tables and the same sRGB test, so the same bytes. Returns false for
    ///     a grey or a table profile, or one with neither model, which convert the whole image; true with <paramref name="sink" /> being
    ///     <paramref name="next" /> itself when the profile is sRGB to 8 bits.
    /// </summary>
    internal static bool TryConvertRgba8Rows(IccProfile profile, IccRenderingIntent intent, bool blackPointCompensation, IRowSink next,
        out IRowSink sink)
    {
        sink = next;
        // The sink keeps its tables for as long as the decode feeds it rows, and is not told when that ends: they are its own, not the pool's.
        if (!TryRgba8Transform(profile, intent, blackPointCompensation, new Vector128<float>[SrgbMatrixTransform8.TableLength], out var transform))
            return false;
        if (transform is { } converts)
            sink = new SrgbMatrixRowSink(converts, next);
        return true;
    }

    /// <summary>
    ///     The transform <see cref="TryConvertRgba8Rows" /> applies to each 8-bit RGBA row, for a decoder that applies it itself as it writes
    ///     the rows: the same tables and the same sRGB test, so the same bytes as <see cref="Convert" />. Returns false for a profile
    ///     <see cref="ConvertsRgba8Rows" /> refuses; true with a null <paramref name="transform" /> when the profile is sRGB to 8 bits.
    ///     The transform reads <paramref name="tables" />, of at least <see cref="SrgbMatrixTransform8.TableLength" /> entries, for as long
    ///     as it is used.
    /// </summary>
    internal static bool TryRgba8Transform(IccProfile profile, IccRenderingIntent intent, bool blackPointCompensation, Vector128<float>[] tables,
        out SrgbMatrixTransform8? transform)
    {
        transform = null;
        if (!ConvertsRgba8Rows(profile, intent) || profile.MatrixShaper is not { } shaper)
            return false;

        IccCurve[] curves = [shaper.Red, shaper.Green, shaper.Blue];
        var input = InputTables(curves, 256);
        var output = Output8.Value;
        var adjustment = IccIntentAdjustment.For(profile, intent, blackPointCompensation);
        SrgbMatrixTransform8 prepared;
        if (adjustment.IsIdentity)
        {
            prepared = SrgbMatrixTransform8.Create(tables, input, Single(Matrix3.Multiply(SrgbSpace.FromXyz, ToDouble(shaper.ToXyz()))),
                default(NoShift), output);
        }
        else
        {
            var (toSrgb, offset) = adjustment.ThenToSrgb();
            prepared = SrgbMatrixTransform8.Create(tables, input, Single(Matrix3.Multiply(toSrgb, ToDouble(shaper.ToXyz()))),
                new Shift((float)offset[0], (float)offset[1], (float)offset[2]), output);
        }

        if (!IsIdentity(prepared))
            transform = prepared;
        return true;
    }

    private static bool ConvertMatrix<TShift>(PixelBuffer image, float[] m, IccCurve[] curves, TShift shift)
        where TShift : struct, IPcsShift
    {
        var channels = image.Format.Channels();
        switch (image.Format.BitsPerChannel())
        {
            case 8:
            {
                var tables = SrgbMatrixTransform8.RentTables();
                try
                {
                    var transform = SrgbMatrixTransform8.Create(tables, InputTables(curves, 256), m, shift, Output8.Value);
                    if (IsIdentity(transform))
                        return false;
                    for (var y = 0; y < image.Height; y++)
                        transform.Apply(image.Row(y), channels);
                    return true;
                }
                finally
                {
                    SrgbMatrixTransform8.Return(tables);
                }
            }
            case 16:
            {
                var input = InputTables(curves, 65536);
                var output = Output16.Value;
                for (var y = 0; y < image.Height; y++)
                    Convert16(MemoryMarshal.Cast<byte, ushort>(image.Row(y)), channels, input, m, shift, output);
                return true;
            }
            default:
                for (var y = 0; y < image.Height; y++)
                    ConvertFloat(MemoryMarshal.Cast<byte, float>(image.Row(y)), channels, curves, m, shift);
                return true;
        }
    }

    private static float[] Single(double[] values) => Array.ConvertAll(values, v => (float)v);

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

    private static void Convert16<TShift>(Span<ushort> row, int channels, float[][] input, float[] m, TShift shift, ushort[] output)
        where TShift : struct, IPcsShift
    {
        var (red, green, blue) = (input[0], input[1], input[2]);
        for (var i = 0; i + 2 < row.Length; i += channels)
        {
            var r = red[row[i]];
            var g = green[row[i + 1]];
            var b = blue[row[i + 2]];
            row[i] = output[Index(shift.Red(m[0] * r + m[1] * g + m[2] * b))];
            row[i + 1] = output[Index(shift.Green(m[3] * r + m[4] * g + m[5] * b))];
            row[i + 2] = output[Index(shift.Blue(m[6] * r + m[7] * g + m[8] * b))];
        }
    }

    private static void ConvertFloat<TShift>(Span<float> row, int channels, IccCurve[] curves, float[] m, TShift shift)
        where TShift : struct, IPcsShift
    {
        for (var i = 0; i + 2 < row.Length; i += channels)
        {
            var r = curves[0].Evaluate(row[i]);
            var g = curves[1].Evaluate(row[i + 1]);
            var b = curves[2].Evaluate(row[i + 2]);
            row[i] = (float)SrgbSpace.Encode(shift.Red(m[0] * r + m[1] * g + m[2] * b));
            row[i + 1] = (float)SrgbSpace.Encode(shift.Green(m[3] * r + m[4] * g + m[5] * b));
            row[i + 2] = (float)SrgbSpace.Encode(shift.Blue(m[6] * r + m[7] * g + m[8] * b));
        }
    }

    // Whether the 8-bit conversion gives back every colour of a 9-level cube and every level of each channel's ramp.
    private static bool IsIdentity(SrgbMatrixTransform8 transform)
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
            transform.Apply(pixel, 3);
            return pixel[0] == r && pixel[1] == g && pixel[2] == b;
        }
    }
}
