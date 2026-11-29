using Pragmatic.Imaging.Codecs.Color;

namespace Pragmatic.Imaging.Engine;

/// <summary>This module's rendering intent as the colour engine's, whose numbers are ICC's.</summary>
internal static class IntentMapping
{
    public static IccRenderingIntent ToIcc(RenderingIntent intent) => intent switch
    {
        RenderingIntent.RelativeColorimetric => IccRenderingIntent.RelativeColorimetric,
        RenderingIntent.Perceptual => IccRenderingIntent.Perceptual,
        RenderingIntent.Saturation => IccRenderingIntent.Saturation,
        RenderingIntent.AbsoluteColorimetric => IccRenderingIntent.AbsoluteColorimetric,
        _ => throw new ArgumentOutOfRangeException(nameof(intent), intent, "Not a rendering intent."),
    };
}
