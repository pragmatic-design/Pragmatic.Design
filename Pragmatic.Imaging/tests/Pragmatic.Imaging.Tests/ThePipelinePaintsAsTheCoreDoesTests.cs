using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     <see cref="ImagePipeline.Fill" /> and <see cref="ImagePipeline.Stroke" /> with a gradient or a pattern, a blend mode
///     and an opacity draw what the core draws, on a photograph loaded and encoded through the pipeline. The paints
///     themselves are measured against Skia in the codec suite.
/// </summary>
public class ThePipelinePaintsAsTheCoreDoesTests
{
    private static readonly string Photograph = Path.Combine(AppContext.BaseDirectory, "References", "Photographs", "astronaut.png");

    [Fact]
    public void A_gradient_fill_and_a_pattern_stroke_are_the_cores()
    {
        var gradient = new RadialGradient(new Vector2(200.3f, 150.6f), 90.2f,
            [new GradientStop(0f, new Rgba(255, 220, 40)), new GradientStop(1f, new Rgba(30, 60, 200, 90))], SpreadMethod.Reflect);
        using var tile = new PixelBuffer(5, 5);
        for (var i = 0; i < tile.Pixels.Length; i += 4)
            tile.Pixels[i] = (byte)(i * 9);
        var stripes = new ImagePattern(tile, Matrix3x2.CreateScale(3f));
        var ring = new VectorPath().AddEllipse(200, 150, 120, 90);
        var style = new StrokeStyle(14);
        using var photo = PngDecoder.Decode(File.ReadAllBytes(Photograph));
        using var expected = PixelGeometry.Crop(photo, 40, 30, 400, 300);
        using var untouched = PixelGeometry.Crop(photo, 40, 30, 400, 300);
        ImageDrawing.Fill(expected, ring, gradient, FillRule.NonZero, BlendMode.Multiply, 0.8f);
        ImageDrawing.Stroke(expected, ring, stripes, style, BlendMode.Screen, 0.5f);

        using var pipeline = ImagePipeline.Load(File.ReadAllBytes(Photograph));
        var encoded = pipeline.Crop(40, 30, 400, 300)
            .Fill(ring, gradient, FillRule.NonZero, BlendMode.Multiply, 0.8f)
            .Stroke(ring, stripes, style, BlendMode.Screen, 0.5f)
            .Encode(ImageFormat.Png);

        using var actual = PngDecoder.Decode(encoded);
        actual.Pixels.ToArray().Should().Equal(expected.Pixels.ToArray());
        actual.Pixels.ToArray().Should().NotEqual(untouched.Pixels.ToArray());
    }
}
