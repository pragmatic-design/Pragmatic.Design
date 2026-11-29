namespace Pragmatic.Imaging.Tests;

/// <summary>
///     <see cref="ImagingOptions.RenderingIntent" /> and <see cref="ImagingOptions.BlackPointCompensation" /> against
///     LittleCMS converting the same chart with the same intent and flag:
///     <list type="bullet">
///         <item>
///             two LUT profiles with a different table for each intent and a black above zero, version 2 with XYZ and
///             version 4 with Lab;
///         </item>
///         <item>a scanner profile whose media white is D65;</item>
///         <item>two matrix profiles, where the intents are one transform.</item>
///     </list>
///     scripts/visual-references.py icc made them all.
/// </summary>
public class AProfileConvertsWithTheIntentAskedForTests
{
    public static TheoryData<string, string> Cases()
    {
        var cases = new TheoryData<string, string>();
        foreach (var profile in new[] { "Intents-mft2-XYZ-v2", "Intents-mAB-Lab-v4", "Scanner-v2", "DisplayP3-v4", "AdobeCompat-v2" })
        {
            foreach (var variant in new[] { "perceptual", "relative", "relative-bpc", "saturation", "absolute" })
                cases.Add(profile, variant);
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_png_loads_as_littlecms_converts_it_with_the_intent(string profile, string variant)
    {
        var options = new ImagingOptions
        {
            RenderingIntent = variant switch
            {
                "perceptual" => RenderingIntent.Perceptual,
                "saturation" => RenderingIntent.Saturation,
                "absolute" => RenderingIntent.AbsoluteColorimetric,
                _ => RenderingIntent.RelativeColorimetric,
            },
            BlackPointCompensation = variant == "relative-bpc",
        };

        AnEmbeddedColourProfileConvertsToSrgbTests.AssertMatches($"chart-{profile}.png", $"intent-{profile}-{variant}.png", options);
    }
}
