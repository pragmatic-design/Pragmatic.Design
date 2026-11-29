namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     The device-to-connection-space transform of a LUT-based RGB profile (an <c>A2B</c> tag), as the stages of a
///     <c>lutAtoBType</c>: A curves, a colour lookup table, M curves, a matrix with offsets, and B curves, each optional
///     but the B curves. A <c>lut8Type</c> or <c>lut16Type</c> is the same with input curves as A, output curves as B, and
///     no M curves or matrix (its matrix applies to XYZ input only, not to RGB). The result is decoded from the connection
///     space's encoding to XYZ relative to D50.
/// </summary>
internal sealed class IccLut(
    IccCurve[]? a, IccLutTable? clut, IccCurve[]? m, float[]? matrix, IccCurve[] b, IccLutEncoding encoding)
{
    private static readonly double[] D50 = [0.9642, 1.0, 0.8249];

    /// <summary>The XYZ (D50) of the device colour <paramref name="red" />, <paramref name="green" />, <paramref name="blue" />, each 0 to 1.</summary>
    /// <param name="red">The device's red, 0 to 1.</param>
    /// <param name="green">The device's green, 0 to 1.</param>
    /// <param name="blue">The device's blue, 0 to 1.</param>
    /// <param name="xyz">Where the result goes.</param>
    /// <param name="onWords">
    ///     Round where LittleCMS's evaluator works on 16-bit words: the output of a sampled curve, and the input and output
    ///     of the lookup table. The references are LittleCMS's, and on a colour whose exact result falls half a level from
    ///     two 8-bit values those roundings decide which one (#984). Without, every stage is evaluated in floating point.
    /// </param>
    public void Evaluate(float red, float green, float blue, Span<double> xyz, bool onWords = false)
    {
        Span<float> v = [red, green, blue];
        Apply(a, v, onWords);
        if (clut is not null)
        {
            if (onWords)
                ToWords(v);
            clut.Evaluate(v[0], v[1], v[2], v);
            if (onWords)
                ToWords(v);
        }

        Apply(m, v, onWords);
        if (matrix is not null)
        {
            var (x, y, z) = (v[0], v[1], v[2]);
            for (var i = 0; i < 3; i++)
                v[i] = matrix[i * 3] * x + matrix[i * 3 + 1] * y + matrix[i * 3 + 2] * z + matrix[9 + i];
        }

        Apply(b, v, onWords);
        Decode(v, xyz);
    }

    private static void Apply(IccCurve[]? curves, Span<float> v, bool onWords)
    {
        if (curves is null)
            return;
        for (var i = 0; i < 3; i++)
        {
            v[i] = curves[i].Evaluate(v[i]);
            if (onWords && curves[i].IsSampled)
                v[i] = Word(v[i]);
        }
    }

    private static void ToWords(Span<float> v)
    {
        for (var i = 0; i < 3; i++)
            v[i] = Word(v[i]);
    }

    // The 16-bit word LittleCMS saturates to (half a word and down), as 0 to 1.
    private static float Word(float value) => MathF.Floor(Math.Clamp(value, 0f, 1f) * 65535f + 0.5f) / 65535f;

    // The connection space's numbers, 0 to 1 as the tables hold them, to XYZ relative to D50.
    private void Decode(ReadOnlySpan<float> v, Span<double> xyz)
    {
        switch (encoding)
        {
            case IccLutEncoding.Xyz:
                // u1Fixed15: 1.0 is 0x8000 of 0xFFFF.
                for (var i = 0; i < 3; i++)
                    xyz[i] = v[i] * 65535.0 / 32768.0;
                return;
            case IccLutEncoding.LabLegacy16:
                // Version 2's 16-bit Lab: L 100 at 0xFF00, a and b 0 at 0x8000, one unit every 0x100.
                LabToXyz(v[0] * 65535.0 / 65280.0 * 100.0, v[1] * 65535.0 / 256.0 - 128.0, v[2] * 65535.0 / 256.0 - 128.0, xyz);
                return;
            default:
                // Version 4's Lab, and lut8Type's: L 0 to 100 and a, b -128 to 127 over the whole range.
                LabToXyz(v[0] * 100.0, v[1] * 255.0 - 128.0, v[2] * 255.0 - 128.0, xyz);
                return;
        }
    }

    private static void LabToXyz(double l, double a, double b, Span<double> xyz)
    {
        var fy = (l + 16) / 116;
        xyz[0] = D50[0] * Inverse(fy + a / 500);
        xyz[1] = D50[1] * Inverse(fy);
        xyz[2] = D50[2] * Inverse(fy - b / 200);
    }

    private static double Inverse(double t)
    {
        const double delta = 6.0 / 29.0;
        return t > delta ? t * t * t : 3 * delta * delta * (t - 4.0 / 29.0);
    }
}
