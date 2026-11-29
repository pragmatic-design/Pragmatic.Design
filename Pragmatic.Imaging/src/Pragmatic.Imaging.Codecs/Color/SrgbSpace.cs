namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     sRGB as the destination of every conversion, built the way LittleCMS builds its own: the Rec. 709 primaries and
///     the D65 white (x 0.3127, y 0.3290) give the RGB-to-XYZ matrix, adapted to the D50 connection space with Bradford,
///     and the tone curve is IEC 61966-2-1's, ICC parametric function 4.
/// </summary>
internal static class SrgbSpace
{
    /// <summary>The D50 white of the connection space, as ICC and LittleCMS give it.</summary>
    private static readonly double[] D50 = [0.9642, 1.0, 0.8249];

    private static readonly double[] Bradford =
    [
        0.8951, 0.2664, -0.1614,
        -0.7502, 1.7135, 0.0367,
        0.0389, -0.0685, 1.0296,
    ];

    /// <summary>The sRGB-to-XYZ matrix in the D50 connection space, row-major.</summary>
    public static readonly double[] ToXyz = BuildToXyz();

    /// <summary>Its inverse: XYZ (D50) to linear sRGB.</summary>
    public static readonly double[] FromXyz = Matrix3.Invert(ToXyz);

    /// <summary>The encoded value of linear value <paramref name="linear" />, both 0 to 1, the inverse of function 4.</summary>
    public static double Encode(double linear)
    {
        if (linear <= 0.0)
            return 0.0;
        if (linear >= 1.0)
            return 1.0;
        return linear <= 0.0031308 ? linear * 12.92 : 1.055 * Math.Pow(linear, 1.0 / 2.4) - 0.055;
    }

    private static double[] BuildToXyz()
    {
        (double X, double Y)[] primaries = [(0.64, 0.33), (0.30, 0.60), (0.15, 0.06)];
        var (wx, wy) = (0.3127, 0.3290);
        var white = new[] { wx / wy, 1.0, (1 - wx - wy) / wy };

        // The primaries' XYZ at unit luminance as columns, scaled so that full RGB gives the white.
        double[] columns =
        [
            primaries[0].X / primaries[0].Y, primaries[1].X / primaries[1].Y, primaries[2].X / primaries[2].Y,
            1, 1, 1,
            (1 - primaries[0].X - primaries[0].Y) / primaries[0].Y, (1 - primaries[1].X - primaries[1].Y) / primaries[1].Y,
            (1 - primaries[2].X - primaries[2].Y) / primaries[2].Y,
        ];
        var scale = Matrix3.Times(Matrix3.Invert(columns), white[0], white[1], white[2]);
        var d65 = Matrix3.Multiply(columns, Matrix3.Diagonal(scale[0], scale[1], scale[2]));

        // Bradford from D65 to D50: into the cone space, scale each cone by the ratio of the whites, and back.
        var source = Matrix3.Times(Bradford, white[0], white[1], white[2]);
        var target = Matrix3.Times(Bradford, D50[0], D50[1], D50[2]);
        var adaptation = Matrix3.Multiply(
            Matrix3.Invert(Bradford),
            Matrix3.Multiply(Matrix3.Diagonal(target[0] / source[0], target[1] / source[1], target[2] / source[2]), Bradford));
        return Matrix3.Multiply(adaptation, d65);
    }
}
