using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Color;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     A JPEG with a matrix/TRC profile is converted to sRGB a row at a time, as the decoder writes each row (#1053). The bytes are
///     those of decoding the whole image and then converting it, for every intent and with black-point compensation or without.
/// </summary>
public class AJpegConvertedWhileDecodingIsTheWholeImageConversionTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Icc");

    [Theory]
    [InlineData("AdobeCompat-v4", RenderingIntent.RelativeColorimetric, false)]
    [InlineData("AdobeCompat-v4", RenderingIntent.RelativeColorimetric, true)]
    [InlineData("AdobeCompat-v4", RenderingIntent.Perceptual, false)]
    [InlineData("AdobeCompat-v4", RenderingIntent.AbsoluteColorimetric, false)]
    [InlineData("DisplayP3-v4", RenderingIntent.RelativeColorimetric, false)]
    [InlineData("DisplayP3-v4", RenderingIntent.Saturation, true)]
    public void A_load_gives_the_bytes_of_decoding_then_converting(string profile, RenderingIntent intent, bool blackPointCompensation)
    {
        var file = File.ReadAllBytes(Path.Combine(Files, $"chart-{profile}.jpg"));
        var options = new ImagingOptions { RenderingIntent = intent, BlackPointCompensation = blackPointCompensation };

        using var expected = JpegDecoder.Decode(file);
        SrgbConversion.Convert(expected, IccProfile.Parse(File.ReadAllBytes(Path.Combine(Files, $"{profile}.icc"))), ToIcc(intent),
            blackPointCompensation).Should().BeTrue();

        using var pipeline = ImagePipeline.Load(file, options);
        var actual = AnEmbeddedColourProfileConvertsToSrgbTests.DecodeWithSkia(pipeline.Encode(ImageFormat.Png));

        (actual.Width, actual.Height).Should().Be((expected.Width, expected.Height));
        actual.Pixels.AsSpan().SequenceEqual(expected.Pixels).Should().BeTrue($"{profile}, {intent}: the load's bytes are the conversion's");
    }

    private static IccRenderingIntent ToIcc(RenderingIntent intent) => intent switch
    {
        RenderingIntent.Perceptual => IccRenderingIntent.Perceptual,
        RenderingIntent.Saturation => IccRenderingIntent.Saturation,
        RenderingIntent.AbsoluteColorimetric => IccRenderingIntent.AbsoluteColorimetric,
        _ => IccRenderingIntent.RelativeColorimetric,
    };
}
