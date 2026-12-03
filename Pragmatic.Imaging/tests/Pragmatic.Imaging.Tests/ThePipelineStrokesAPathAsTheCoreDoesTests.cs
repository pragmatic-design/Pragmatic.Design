using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     <see cref="ImagePipeline.Stroke" /> draws what <see cref="ImageDrawing.Stroke" /> draws, after the operations before
///     it, on a photograph loaded and encoded through the pipeline. The stroke itself is measured against Skia and against
///     exact area in the codec suite.
/// </summary>
public class ThePipelineStrokesAPathAsTheCoreDoesTests
{
    private static readonly string Photograph = Path.Combine(AppContext.BaseDirectory, "References", "Photographs", "astronaut.png");

    [Fact]
    public void A_stroke_after_a_crop_is_the_cores_stroke_on_the_cropped_image()
    {
        var zigzag = new VectorPath().MoveTo(20.3f, 250.6f).LineTo(120.2f, 40.4f).LineTo(220.7f, 240.1f).CubicTo(300.4f, 20.8f, 360.6f, 60.3f, 380.2f, 280.5f);
        var style = new StrokeStyle(9) { Join = LineJoin.Round, Cap = LineCap.Square, Dashes = [40, 12, 6, 12] };
        using var photo = PngDecoder.Decode(File.ReadAllBytes(Photograph));
        using var expected = PixelGeometry.Crop(photo, 40, 30, 400, 300);
        using var untouched = PixelGeometry.Crop(photo, 40, 30, 400, 300);
        ImageDrawing.Stroke(expected, zigzag, new Rgba(250, 200, 20, 220), style);

        using var pipeline = ImagePipeline.Load(File.ReadAllBytes(Photograph));
        var encoded = pipeline.Crop(40, 30, 400, 300)
            .Stroke(zigzag, new Rgba(250, 200, 20, 220), style)
            .Encode(ImageFormat.Png);

        using var actual = PngDecoder.Decode(encoded);
        actual.Pixels.ToArray().Should().Equal(expected.Pixels.ToArray());
        actual.Pixels.ToArray().Should().NotEqual(untouched.Pixels.ToArray());
    }

    [Fact]
    public void A_disposed_pipeline_refuses_to_stroke()
    {
        var pipeline = ImagePipeline.Load(File.ReadAllBytes(Photograph));
        pipeline.Dispose();

        Assert.Throws<ObjectDisposedException>(() => pipeline.Stroke(new VectorPath().AddRectangle(0, 0, 4, 4), Rgba.Black, new StrokeStyle(1)));
    }
}
