using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     <see cref="ImagePipeline.DrawText" /> and <see cref="ImagePipeline.WatermarkText" /> draw what the core draws, on a
///     photograph loaded and encoded through the pipeline. The text itself is measured against Skia in the codec suite.
/// </summary>
public class ThePipelineDrawsTextAsTheCoreDoesTests
{
    private static readonly string Photograph = Path.Combine(AppContext.BaseDirectory, "References", "Photographs", "astronaut.png");

    [Fact]
    public void Text_and_a_text_watermark_after_a_crop_are_the_cores()
    {
        var title = new TextStyle(Font.DefaultBold, 36) { Alignment = TextAlignment.Center };
        var mark = new TextStyle(Font.Default, 18);
        using var photo = PngDecoder.Decode(File.ReadAllBytes(Photograph));
        using var expected = PixelGeometry.Crop(photo, 40, 30, 400, 300);
        using var untouched = PixelGeometry.Crop(photo, 40, 30, 400, 300);
        ImageDrawing.DrawText(expected, "Astronaut\nin orbit", 200, 60, title, new Rgba(255, 255, 255, 230));
        ImageDrawing.WatermarkText(expected, "© NASA", mark, Rgba.White, WatermarkPosition.BottomRight, 10, 0.7f);

        using var pipeline = ImagePipeline.Load(File.ReadAllBytes(Photograph));
        var encoded = pipeline.Crop(40, 30, 400, 300)
            .DrawText("Astronaut\nin orbit", 200, 60, title, new Rgba(255, 255, 255, 230))
            .WatermarkText("© NASA", mark, Rgba.White, WatermarkPosition.BottomRight, 10, 0.7f)
            .Encode(ImageFormat.Png);

        using var actual = PngDecoder.Decode(encoded);
        actual.Pixels.ToArray().Should().Equal(expected.Pixels.ToArray());
        actual.Pixels.ToArray().Should().NotEqual(untouched.Pixels.ToArray());
    }
}
