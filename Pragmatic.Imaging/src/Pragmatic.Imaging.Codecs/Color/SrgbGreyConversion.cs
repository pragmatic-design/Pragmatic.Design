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
    public static bool Convert(PixelBuffer image, IccCurve curve)
    {
        var colours = image.Format.IsGray() ? 1 : 3;
        var channels = image.Format.Channels();
        switch (image.Format.BitsPerChannel())
        {
            case 8:
            {
                var table = Table(curve, 256, v => (byte)v);
                if (IsIdentity(table))
                    return false;
                for (var y = 0; y < image.Height; y++)
                    Apply(image.Row(y), channels, colours, table);
                return true;
            }
            case 16:
            {
                var table = Table(curve, 65536, v => (ushort)v);
                for (var y = 0; y < image.Height; y++)
                    Apply(MemoryMarshal.Cast<byte, ushort>(image.Row(y)), channels, colours, table);
                return true;
            }
            default:
                for (var y = 0; y < image.Height; y++)
                {
                    var row = MemoryMarshal.Cast<byte, float>(image.Row(y));
                    for (var i = 0; i < row.Length; i += channels)
                    {
                        for (var c = 0; c < colours; c++)
                            row[i + c] = (float)SrgbSpace.Encode(curve.Evaluate(row[i + c]));
                    }
                }

                return true;
        }
    }

    // The sRGB level of every level of the depth.
    private static T[] Table<T>(IccCurve curve, int levels, Func<int, T> cast)
    {
        var top = levels - 1;
        var table = new T[levels];
        for (var v = 0; v < levels; v++)
            table[v] = cast((int)Math.Round(SrgbSpace.Encode(curve.Evaluate(v / (float)top)) * top, MidpointRounding.AwayFromZero));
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

    private static void Apply(Span<byte> row, int channels, int colours, byte[] table)
    {
        for (var i = 0; i < row.Length; i += channels)
        {
            for (var c = 0; c < colours; c++)
                row[i + c] = table[row[i + c]];
        }
    }

    private static void Apply(Span<ushort> row, int channels, int colours, ushort[] table)
    {
        for (var i = 0; i < row.Length; i += channels)
        {
            for (var c = 0; c < colours; c++)
                row[i + c] = table[row[i + c]];
        }
    }
}
