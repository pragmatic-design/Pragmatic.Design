namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>The four rendering intents of ICC.1, with the numbers the specification gives them.</summary>
public enum IccRenderingIntent
{
    /// <summary>The profile's perceptual table (<c>A2B0</c>): out-of-gamut colours compressed with the rest.</summary>
    Perceptual = 0,

    /// <summary>Colours as measured, relative to each medium's white (<c>A2B1</c>): what a browser shows.</summary>
    RelativeColorimetric = 1,

    /// <summary>The profile's saturation table (<c>A2B2</c>): vivid colours kept vivid, for charts and graphics.</summary>
    Saturation = 2,

    /// <summary>Colours as measured, the source medium's white kept rather than mapped to the destination's.</summary>
    AbsoluteColorimetric = 3,
}
