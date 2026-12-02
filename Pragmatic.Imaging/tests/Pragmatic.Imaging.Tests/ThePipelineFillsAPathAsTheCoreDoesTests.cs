using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     <see cref="ImagePipeline.Fill" /> draws what <see cref="ImageDrawing.Fill" /> draws, after the operations before it,
///     on a photograph loaded and encoded through the pipeline. The drawing itself is measured against Skia and against
///     exact area in the codec suite.
/// </summary>
public class ThePipelineFillsAPathAsTheCoreDoesTests
{
    private static readonly string Photograph = Path.Combine(AppContext.BaseDirectory, "References", "Photographs", "astronaut.png");

    [Fact]
    public void A_fill_after_a_crop_is_the_cores_fill_on_the_cropped_image()
    {
        var star = Star();
        var badge = new VectorPath().AddEllipse(0, 0, 60, 30).Transform(Matrix3x2.CreateRotation(-0.4f) * Matrix3x2.CreateTranslation(300.5f, 90.25f));
        using var photo = PngDecoder.Decode(File.ReadAllBytes(Photograph));
        using var expected = PixelGeometry.Crop(photo, 40, 30, 400, 300);
        ImageDrawing.Fill(expected, star, new Rgba(250, 200, 20, 220), FillRule.EvenOdd);
        ImageDrawing.Fill(expected, badge, new Rgba(20, 90, 200, 160));

        using var pipeline = ImagePipeline.Load(File.ReadAllBytes(Photograph));
        var encoded = pipeline.Crop(40, 30, 400, 300)
            .Fill(star, new Rgba(250, 200, 20, 220), FillRule.EvenOdd)
            .Fill(badge, new Rgba(20, 90, 200, 160))
            .Encode(ImageFormat.Png);

        using var actual = PngDecoder.Decode(encoded);
        actual.Pixels.ToArray().Should().Equal(expected.Pixels.ToArray());
        // And it drew something, so the equality above is not two untouched crops.
        actual.Pixels.ToArray().Should().NotEqual(PixelsOfCrop());
    }

    [Fact]
    public void A_disposed_pipeline_refuses_to_fill()
    {
        var pipeline = ImagePipeline.Load(File.ReadAllBytes(Photograph));
        pipeline.Dispose();

        Assert.Throws<ObjectDisposedException>(() => pipeline.Fill(new VectorPath().AddRectangle(0, 0, 4, 4), Rgba.Black));
    }

    private static byte[] PixelsOfCrop()
    {
        using var photo = PngDecoder.Decode(File.ReadAllBytes(Photograph));
        using var crop = PixelGeometry.Crop(photo, 40, 30, 400, 300);
        return crop.Pixels.ToArray();
    }

    private static VectorPath Star()
    {
        var path = new VectorPath();
        for (var i = 0; i < 5; i++)
        {
            var angle = -MathF.PI / 2 + i * 4 * MathF.PI / 5;
            var (x, y) = (150.3f + 110 * MathF.Cos(angle), 160.6f + 110 * MathF.Sin(angle));
            if (i == 0)
                path.MoveTo(x, y);
            else
                path.LineTo(x, y);
        }

        return path.Close();
    }
}
