namespace Pragmatic.Imaging;

/// <summary>How an embedded ICC profile's colours are mapped to sRGB at load.</summary>
public enum RenderingIntent
{
    /// <summary>Colours as measured, relative to each medium's white: what a browser shows. The default.</summary>
    RelativeColorimetric,

    /// <summary>The profile's perceptual table: out-of-gamut colours compressed with the rest, shadows mapped to sRGB's black.</summary>
    Perceptual,

    /// <summary>The profile's saturation table: vivid colours kept vivid, for charts and graphics.</summary>
    Saturation,

    /// <summary>Colours as measured, the source medium's white kept: a scan of yellowed paper stays yellowed.</summary>
    AbsoluteColorimetric,
}
