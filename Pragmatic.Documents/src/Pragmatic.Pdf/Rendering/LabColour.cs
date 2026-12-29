using Pragmatic.Imaging.Codecs;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     CIE L*a*b* (ISO 32000-1 §8.6.5.4) to sRGB: L*, a* and b* to XYZ relative to the space's white point, that white adapted
///     to D65 by the Bradford transform, then sRGB's matrix and tone curve. A colour outside sRGB's gamut is clipped.
/// </summary>
internal readonly struct LabColour
{
    // Bradford's cone response matrix and its inverse.
    private static readonly double[] Bradford = [0.8951, 0.2664, -0.1614, -0.7502, 1.7135, 0.0367, 0.0389, -0.0685, 1.0296];
    private static readonly double[] BradfordInverse = [0.9869929, -0.1470543, 0.1599627, 0.4323053, 0.5183603, 0.0492912, -0.0085287, 0.0400428, 0.9684867];
    private static readonly double[] D65 = [0.95047, 1.0, 1.08883];

    // From XYZ under D65 to linear sRGB (IEC 61966-2-1).
    private static readonly double[] ToLinearSrgb = [3.2404542, -1.5371385, -0.4985314, -0.9692660, 1.8760108, 0.0415560, 0.0556434, -0.2040259, 1.0572252];

    private readonly double[] _white;
    private readonly double[] _adapt;

    /// <param name="white">The space's diffuse white point, X, Y (1) and Z.</param>
    public LabColour(double[] white)
    {
        _white = white;
        var source = Times(Bradford, white);
        var target = Times(Bradford, D65);
        // Each cone response scaled from the source white's to D65's, between Bradford's matrix and its inverse.
        var scale = new double[9];
        for (var i = 0; i < 3; i++)
            scale[i * 4] = source[i] != 0 ? target[i] / source[i] : 1;
        _adapt = Multiply(BradfordInverse, Multiply(scale, Bradford));
    }

    public Rgba ToRgba(double l, double a, double b)
    {
        var fy = (l + 16) / 116;
        var fx = fy + a / 500;
        var fz = fy - b / 200;
        double[] xyz = [_white[0] * Inverse(fx), _white[1] * Inverse(fy), _white[2] * Inverse(fz)];
        var linear = Times(ToLinearSrgb, Times(_adapt, xyz));
        return new Rgba(Encode(linear[0]), Encode(linear[1]), Encode(linear[2]));
    }

    // The inverse of the L*a*b* compression: the cube above 6/29, a line below it.
    private static double Inverse(double t) => t > 6.0 / 29 ? t * t * t : 108.0 / 841 * (t - 4.0 / 29);

    private static byte Encode(double linear)
    {
        var clipped = Math.Clamp(linear, 0, 1);
        var encoded = clipped <= 0.0031308 ? 12.92 * clipped : 1.055 * Math.Pow(clipped, 1 / 2.4) - 0.055;
        return (byte)Math.Clamp((int)Math.Round(encoded * 255), 0, 255);
    }

    private static double[] Times(double[] m, double[] v) =>
        [m[0] * v[0] + m[1] * v[1] + m[2] * v[2], m[3] * v[0] + m[4] * v[1] + m[5] * v[2], m[6] * v[0] + m[7] * v[1] + m[8] * v[2]];

    private static double[] Multiply(double[] a, double[] b)
    {
        var m = new double[9];
        for (var r = 0; r < 3; r++)
            for (var c = 0; c < 3; c++)
                m[r * 3 + c] = a[r * 3] * b[c] + a[r * 3 + 1] * b[3 + c] + a[r * 3 + 2] * b[6 + c];
        return m;
    }
}
