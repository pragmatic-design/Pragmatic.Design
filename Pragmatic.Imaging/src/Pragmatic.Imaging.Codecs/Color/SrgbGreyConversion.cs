using System.Runtime.InteropServices;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     Converts pixels described by a grey profile to sRGB, in place: each level through the profile's tone curve to the
///     luminance Y of the connection space's grey axis, D50 times Y, which sRGB's matrix (<see cref="SrgbSpace" />) takes
///     to Y on every channel, since it maps its white to D50; then sRGB's tone curve. What LittleCMS gives a grey image
///     converted to its sRGB. Every colour channel goes through the same curve and alpha is left alone, so a grey image
///     stored as RGBA, as the decoders store one of 8 bits, converts as its one channel would.
/// </summary>
internal static class SrgbGreyConversion
{
    /// <summary>Returns false, the pixels untouched, when the curve leaves every 8-bit level as it is.</summary>
    /// <param name="image">The pixels, converted in place.</param>
    /// <param name="curve">The profile's tone curve.</param>
    /// <param name="adjustment">
    ///     The intent's adjustment of the connection space. With it, channel c's linear value is k_c × Y + o_c, where k and
    ///     o are the adjustment followed by sRGB's matrix applied to D50 × Y: a channel each, since the adjustment need not
    ///     keep the grey axis grey (the absolute intent's media white).
    /// </param>
    public static bool Convert(PixelBuffer image, IccCurve curve, PcsAdjustment adjustment)
    {
        var colours = image.Format.IsGray() ? 1 : 3;
        var channels = image.Format.Channels();
        var (k, o) = Coefficients(adjustment, colours);
        switch (image.Format.BitsPerChannel())
        {
            case 8:
            {
                var tables = Tables(curve, 256, k, o, v => (byte)v);
                if (tables.All(IsIdentity))
                    return false;
                for (var y = 0; y < image.Height; y++)
                    Apply(image.Row(y), channels, tables);
                return true;
            }
            case 16:
            {
                var tables = Tables(curve, 65536, k, o, v => (ushort)v);
                for (var y = 0; y < image.Height; y++)
                    Apply(MemoryMarshal.Cast<byte, ushort>(image.Row(y)), channels, tables);
                return true;
            }
            default:
                for (var y = 0; y < image.Height; y++)
                {
                    var row = MemoryMarshal.Cast<byte, float>(image.Row(y));
                    for (var i = 0; i < row.Length; i += channels)
                    {
                        for (var c = 0; c < colours; c++)
                            row[i + c] = (float)SrgbSpace.Encode(k[c] * curve.Evaluate(row[i + c]) + o[c]);
                    }
                }

                return true;
        }
    }

    // Each colour channel's k and o; the one channel of a grey buffer takes the green row, sRGB's luminance.
    private static (double[] K, double[] O) Coefficients(PcsAdjustment adjustment, int colours)
    {
        if (adjustment.IsIdentity)
            return (colours == 1 ? [1.0] : [1.0, 1.0, 1.0], colours == 1 ? [0.0] : [0.0, 0.0, 0.0]);
        var (matrix, offset) = adjustment.ThenToSrgb();
        var k = new double[3];
        for (var c = 0; c < 3; c++)
            k[c] = matrix[c * 3] * 0.9642 + matrix[c * 3 + 1] * 1.0 + matrix[c * 3 + 2] * 0.8249;
        return colours == 1 ? ([k[1]], [offset[1]]) : (k, offset);
    }

    // The sRGB level of every level of the depth, for each colour channel.
    private static T[][] Tables<T>(IccCurve curve, int levels, double[] k, double[] o, Func<int, T> cast)
    {
        var tables = new T[k.Length][];
        for (var c = 0; c < k.Length; c++)
        {
            // The identity's channels are the same table: build it once.
            tables[c] = c > 0 && k[c] == k[0] && o[c] == o[0] ? tables[0] : Table(curve, levels, k[c], o[c], cast);
        }

        return tables;
    }

    private static T[] Table<T>(IccCurve curve, int levels, double k, double o, Func<int, T> cast)
    {
        var top = levels - 1;
        var table = new T[levels];
        for (var v = 0; v < levels; v++)
            table[v] = cast((int)Math.Round(SrgbSpace.Encode(k * curve.Evaluate(v / (float)top) + o) * top, MidpointRounding.AwayFromZero));
        return table;
    }

    private static bool IsIdentity(byte[] table)
    {
        for (var v = 0; v < table.Length; v++)
        {
            if (table[v] != v)
                return false;
        }

        return true;
    }

    private static void Apply(Span<byte> row, int channels, byte[][] tables)
    {
        for (var i = 0; i < row.Length; i += channels)
        {
            for (var c = 0; c < tables.Length; c++)
                row[i + c] = tables[c][row[i + c]];
        }
    }

    private static void Apply(Span<ushort> row, int channels, ushort[][] tables)
    {
        for (var i = 0; i < row.Length; i += channels)
        {
            for (var c = 0; c < tables.Length; c++)
                row[i + c] = tables[c][row[i + c]];
        }
    }
}
