namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     The connection-space-to-device transform of a LUT-based profile (a <c>B2A</c> tag), evaluated as LittleCMS evaluates
///     it in a floating-point pipeline: the connection space encoded as the table takes it, then the stages of a
///     <c>lutBtoAType</c> (B curves, a matrix with offsets, M curves, a colour lookup table, A curves, each optional but the
///     B and A curves), or of a <c>lut8Type</c> or <c>lut16Type</c> (a matrix, input curves, the table, output curves). A
///     sampled curve and the table work on 16-bit words, as LittleCMS evaluates its 16-bit stages; a matrix and a parametric
///     curve in floating point. Read only for the black point of a printer's profile (<see cref="IccIntentAdjustment" />).
/// </summary>
internal sealed class IccPcsToDevice(
    IccCurve[]? first, float[]? matrix, IccCurve[]? second, IccLutTable? clut, IccCurve[] last, IccLutEncoding encoding, bool trilinear)
{
    private static readonly double[] D50 = [0.9642, 1.0, 0.8249];

    /// <summary>The device channels the table gives: 4 for CMYK.</summary>
    public int Outputs => last.Length;

    /// <summary>The device values, each 0 to 1, of the Lab (D50) colour <paramref name="l" />, <paramref name="a" />, <paramref name="b" />.</summary>
    /// <param name="l">L*, 0 to 100.</param>
    /// <param name="a">a*.</param>
    /// <param name="b">b*.</param>
    /// <param name="device">Where the result goes: <see cref="Outputs" /> values.</param>
    public void Evaluate(double l, double a, double b, Span<float> device)
    {
        Span<float> v = stackalloc float[3];
        Encode(l, a, b, v);
        Apply(first, v);
        if (matrix is not null)
        {
            var (x, y, z) = (v[0], v[1], v[2]);
            for (var i = 0; i < 3; i++)
                v[i] = matrix[i * 3] * x + matrix[i * 3 + 1] * y + matrix[i * 3 + 2] * z + matrix[9 + i];
        }

        Apply(second, v);
        if (clut is not null)
        {
            ToWords(v);
            clut.Evaluate(v, device, trilinear);
            ToWords(device[..Outputs]);
        }
        else
        {
            // Without a table the stages keep three channels, so only a three-channel device can have none.
            v.CopyTo(device);
        }

        Apply(last, device[..Outputs]);
    }

    // Lab as the table's input takes it: version 4's encoding, which LittleCMS's double Lab is read into, and for a lut16Type
    // of a Lab connection space its V4-to-V2 matrix (_cmsStageAllocLabV4ToV2); XYZ as u1Fixed15, 1.0 at 0x8000 of 0xFFFF.
    private void Encode(double l, double a, double b, Span<float> v)
    {
        switch (encoding)
        {
            case IccLutEncoding.Xyz:
                var fy = (l + 16) / 116;
                v[0] = (float)(D50[0] * Inverse(fy + a / 500) * 32768.0 / 65535.0);
                v[1] = (float)(D50[1] * Inverse(fy) * 32768.0 / 65535.0);
                v[2] = (float)(D50[2] * Inverse(fy - b / 200) * 32768.0 / 65535.0);
                return;
            case IccLutEncoding.LabLegacy16:
                const double v4ToV2 = 65280.0 / 65535.0;
                v[0] = (float)(l / 100 * v4ToV2);
                v[1] = (float)((a + 128) / 255 * v4ToV2);
                v[2] = (float)((b + 128) / 255 * v4ToV2);
                return;
            default:
                v[0] = (float)(l / 100);
                v[1] = (float)((a + 128) / 255);
                v[2] = (float)((b + 128) / 255);
                return;
        }
    }

    // A sampled curve as LittleCMS's cmsEvalToneCurveFloat evaluates it, on a word in and a word out; any other in floating point.
    private static void Apply(IccCurve[]? curves, Span<float> v)
    {
        if (curves is null)
            return;
        for (var i = 0; i < v.Length; i++)
        {
            v[i] = curves[i].IsSampled ? Word(curves[i].Evaluate(Word(v[i]))) : curves[i].Evaluate(v[i]);
        }
    }

    private static void ToWords(Span<float> v)
    {
        for (var i = 0; i < v.Length; i++)
            v[i] = Word(v[i]);
    }

    // The 16-bit word LittleCMS saturates to (_cmsQuickSaturateWord), as 0 to 1.
    private static float Word(float value) => MathF.Floor(Math.Clamp(value, 0f, 1f) * 65535f + 0.5f) / 65535f;

    private static double Inverse(double t)
    {
        const double delta = 6.0 / 29.0;
        return t > delta ? t * t * t : 3 * delta * delta * (t - 4.0 / 29.0);
    }
}
