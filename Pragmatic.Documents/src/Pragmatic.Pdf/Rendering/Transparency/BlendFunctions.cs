using System.Numerics;

namespace Pragmatic.Pdf.Rendering.Transparency;

/// <summary>
///     The blend function B(cb, cs) of each blend mode (ISO 32000-1 §11.3.5), on straight RGB from 0 to 1: the separable
///     ones channel by channel, the non-separable ones on the colour as a whole through its luminosity and saturation.
/// </summary>
internal static class BlendFunctions
{
    public static Vector3 Blend(PdfBlendMode mode, Vector3 backdrop, Vector3 source) => mode switch
    {
        PdfBlendMode.Hue => SetLuminosity(SetSaturation(source, Saturation(backdrop)), Luminosity(backdrop)),
        PdfBlendMode.Saturation => SetLuminosity(SetSaturation(backdrop, Saturation(source)), Luminosity(backdrop)),
        PdfBlendMode.Color => SetLuminosity(source, Luminosity(backdrop)),
        PdfBlendMode.Luminosity => SetLuminosity(backdrop, Luminosity(source)),
        _ => new Vector3(Separable(mode, backdrop.X, source.X), Separable(mode, backdrop.Y, source.Y), Separable(mode, backdrop.Z, source.Z)),
    };

    private static float Separable(PdfBlendMode mode, float cb, float cs) => mode switch
    {
        PdfBlendMode.Multiply => cb * cs,
        PdfBlendMode.Screen => cb + cs - cb * cs,
        PdfBlendMode.Overlay => HardLight(cs, cb),
        PdfBlendMode.Darken => MathF.Min(cb, cs),
        PdfBlendMode.Lighten => MathF.Max(cb, cs),
        PdfBlendMode.ColorDodge => cb <= 0 ? 0 : cs >= 1 ? 1 : MathF.Min(1, cb / (1 - cs)),
        PdfBlendMode.ColorBurn => cb >= 1 ? 1 : cs <= 0 ? 0 : 1 - MathF.Min(1, (1 - cb) / cs),
        PdfBlendMode.HardLight => HardLight(cb, cs),
        PdfBlendMode.SoftLight => SoftLight(cb, cs),
        PdfBlendMode.Difference => MathF.Abs(cb - cs),
        PdfBlendMode.Exclusion => cb + cs - 2 * cb * cs,
        _ => cs,
    };

    private static float HardLight(float cb, float cs) => cs <= 0.5f ? cb * 2 * cs : Screen(cb, 2 * cs - 1);

    private static float Screen(float cb, float cs) => cb + cs - cb * cs;

    private static float SoftLight(float cb, float cs)
    {
        if (cs <= 0.5f)
            return cb - (1 - 2 * cs) * cb * (1 - cb);
        var d = cb <= 0.25f ? ((16 * cb - 12) * cb + 4) * cb : MathF.Sqrt(cb);
        return cb + (2 * cs - 1) * (d - cb);
    }

    private static float Luminosity(Vector3 c) => 0.3f * c.X + 0.59f * c.Y + 0.11f * c.Z;

    private static Vector3 SetLuminosity(Vector3 c, float l) => Clip(c + new Vector3(l - Luminosity(c)));

    private static Vector3 Clip(Vector3 c)
    {
        var l = Luminosity(c);
        var n = MathF.Min(c.X, MathF.Min(c.Y, c.Z));
        var x = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
        if (n < 0 && l - n > 0)
            c = new Vector3(l) + (c - new Vector3(l)) * l / (l - n);
        if (x > 1 && x - l > 0)
            c = new Vector3(l) + (c - new Vector3(l)) * (1 - l) / (x - l);
        return c;
    }

    private static float Saturation(Vector3 c) => MathF.Max(c.X, MathF.Max(c.Y, c.Z)) - MathF.Min(c.X, MathF.Min(c.Y, c.Z));

    // The colour with its largest channel at s, its smallest at 0, the middle one in proportion; grey stays black.
    private static Vector3 SetSaturation(Vector3 c, float s)
    {
        var max = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
        var min = MathF.Min(c.X, MathF.Min(c.Y, c.Z));
        if (max <= min)
            return Vector3.Zero;
        return (c - new Vector3(min)) * s / (max - min);
    }
}
