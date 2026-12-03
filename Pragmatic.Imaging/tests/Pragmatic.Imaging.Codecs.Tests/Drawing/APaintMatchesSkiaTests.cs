using System.Numerics;
using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     Paints against Skia's shaders, the oracle: gradients and an image pattern filled over the whole image, where no edge
///     is anti-aliased and every pixel is the paint's colour composited; then blend modes and opacities on shapes over a
///     coloured background. Compared premultiplied, as Skia holds its pixels.
/// </summary>
/// <remarks>
///     Skia works in 8-bit premultiplied steps where this code works in floats, so a whole-image paint may differ by a
///     step or two: held to 2 steps (measured 2 for each gradient, 1 for the pattern) and a mean of 0.25 (measured 0.15
///     at most). Shapes, whose edges Skia samples, are held as the fills are to the SSIM of #987, 0.98 (measured 0.9992 at
///     least), and a mean of 0.25 (measured 0.16 at most); their largest difference, at the edges, is 18.
/// </remarks>
public class APaintMatchesSkiaTests
{
    private const int Size = 256;
    private const int PaintWorst = 2;
    private const double PaintMean = 0.25;
    private const double MinSsim = 0.98;
    private const double ShapeMean = 0.25;

    private static readonly GradientStop[] Stops =
    [
        new(0.2f, new Rgba(220, 30, 40)), new(0.55f, new Rgba(20, 200, 80)), new(0.9f, new Rgba(40, 40, 220, 128)),
    ];

    public static TheoryData<string> Paints() => new("linear-pad", "linear-repeat", "linear-reflect", "radial-pad", "radial-repeat",
        "radial-reflect", "pattern");

    [Theory]
    [MemberData(nameof(Paints))]
    public void A_paint_over_the_whole_image_matches_skia(string name)
    {
        using var image = Background();
        var (paint, shader) = Build(name);
        using (shader)
        {
            var expected = Skia(image, shader, BlendMode.Normal, 1f, path: null);

            ImageDrawing.Fill(image, new VectorPath().AddRectangle(0, 0, Size, Size), paint);

            var actual = Premultiplied(image);
            Largest(actual, expected).Should().BeLessThanOrEqualTo(PaintWorst, name);
            Mean(actual, expected).Should().BeLessThanOrEqualTo(PaintMean, name);
        }
    }

    public static TheoryData<BlendMode> Modes()
    {
        var data = new TheoryData<BlendMode>();
        foreach (var mode in Enum.GetValues<BlendMode>())
            data.Add(mode);
        return data;
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_shape_in_each_blend_mode_and_at_an_opacity_matches_skia(BlendMode mode)
    {
        using var image = Background();
        var path = new VectorPath().AddEllipse(110.3f, 120.6f, 90.2f, 70.4f).AddEllipse(170.4f, 150.2f, 60.6f, 80.3f);
        using var skiaPath = new SKPathBuilder();
        skiaPath.AddOval(new SKRect(110.3f - 90.2f, 120.6f - 70.4f, 110.3f + 90.2f, 120.6f + 70.4f), SKPathDirection.Clockwise);
        skiaPath.AddOval(new SKRect(170.4f - 60.6f, 150.2f - 80.3f, 170.4f + 60.6f, 150.2f + 80.3f), SKPathDirection.Clockwise);
        using var built = skiaPath.Snapshot();
        var (paint, shader) = Build("linear-reflect");
        using (shader)
        {
            var expected = Skia(image, shader, mode, 0.6f, built);

            ImageDrawing.Fill(image, path, paint, FillRule.NonZero, mode, 0.6f);

            var actual = Premultiplied(image);
            VisualComparison.AssertSimilar(new RgbaImage(Size, Size, actual), new RgbaImage(Size, Size, expected),
                new VisualThresholds { MinSsimLuma = MinSsim }, $"paint {mode}");
            Mean(actual, expected).Should().BeLessThanOrEqualTo(ShapeMean, mode.ToString());
        }
    }

    [Fact]
    public void A_solid_colour_converts_to_a_solid_paint_and_draws_the_same()
    {
        using var viaColour = Background();
        using var viaPaint = Background();
        var path = new VectorPath().AddEllipse(128.3f, 128.6f, 80.2f, 50.7f);

        ImageDrawing.Fill(viaColour, path, new Rgba(30, 90, 200, 180));
        ImageDrawing.Fill(viaPaint, path, new SolidPaint(new Rgba(30, 90, 200, 180)), FillRule.NonZero, BlendMode.Normal, 1f);

        viaColour.Pixels.ToArray().Should().Equal(viaPaint.Pixels.ToArray());
    }

    [Fact]
    public void A_paint_or_an_argument_outside_its_range_is_refused()
    {
        using var image = new PixelBuffer(8, 8);
        var path = new VectorPath().AddRectangle(1, 1, 5, 5);
        using var tile = new PixelBuffer(2, 2);
        Paint[] paints =
        [
            new LinearGradient(Vector2.Zero, Vector2.Zero, Stops), new LinearGradient(Vector2.Zero, Vector2.One, []),
            new LinearGradient(Vector2.Zero, Vector2.One, [new(0.6f, Rgba.Black), new(0.3f, Rgba.White)]),
            new LinearGradient(Vector2.Zero, Vector2.One, [new(1.5f, Rgba.Black)]), new LinearGradient(Vector2.Zero, Vector2.One, Stops, (SpreadMethod)3),
            new RadialGradient(Vector2.One, 0, Stops), new RadialGradient(Vector2.One, float.NaN, Stops),
            new ImagePattern(tile, Matrix3x2.CreateScale(0)),
        ];

        foreach (var paint in paints)
            Assert.Throws<ArgumentOutOfRangeException>(() => ImageDrawing.Fill(image, path, paint));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageDrawing.Fill(image, path, Rgba.Black, FillRule.NonZero, (BlendMode)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageDrawing.Fill(image, path, Rgba.Black, FillRule.NonZero, BlendMode.Normal, 1.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageDrawing.Stroke(image, path, Rgba.Black, new StrokeStyle(1), BlendMode.Normal, -0.1f));
    }

    private static (Paint Paint, SKShader Shader) Build(string name)
    {
        var colours = Stops.Select(s => new SKColor(s.Colour.R, s.Colour.G, s.Colour.B, s.Colour.A)).ToArray();
        var positions = Stops.Select(s => s.Offset).ToArray();
        switch (name)
        {
            case "linear-pad":
            case "linear-repeat":
            case "linear-reflect":
            {
                var spread = Spread(name);
                var (start, end) = spread == SpreadMethod.Pad ? (new Vector2(40.5f, 30.2f), new Vector2(210.3f, 190.7f)) : (new Vector2(100.2f, 100.6f), new Vector2(140.7f, 131.3f));
                return (new LinearGradient(start, end, Stops, spread),
                    SKShader.CreateLinearGradient(new SKPoint(start.X, start.Y), new SKPoint(end.X, end.Y), colours, positions, Tile(spread)));
            }

            case "radial-pad":
            case "radial-repeat":
            case "radial-reflect":
            {
                var spread = Spread(name);
                var radius = spread == SpreadMethod.Pad ? 110.4f : 37.3f;
                return (new RadialGradient(new Vector2(120.3f, 130.6f), radius, Stops, spread),
                    SKShader.CreateRadialGradient(new SKPoint(120.3f, 130.6f), radius, colours, positions, Tile(spread)));
            }

            default:
            {
                using var tile = Tile();
                var transform = Matrix3x2.CreateScale(2.5f) * Matrix3x2.CreateRotation(0.4f) * Matrix3x2.CreateTranslation(13.3f, 7.6f);
                // Premultiplied, as the pattern keeps it: Skia filters an unpremultiplied image before premultiplying,
                // which mixes in the colour of the more transparent pixels (25 steps from this code here).
                using var bitmap = new SKBitmap(new SKImageInfo(tile.Width, tile.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
                Marshal.Copy(Premultiplied(tile), 0, bitmap.GetPixels(), tile.ByteLength);
                using var skImage = SKImage.FromBitmap(bitmap);
                var matrix = new SKMatrix(transform.M11, transform.M21, transform.M31, transform.M12, transform.M22, transform.M32, 0, 0, 1);
                return (new ImagePattern(tile, transform),
                    skImage.ToShader(SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, new SKSamplingOptions(SKFilterMode.Linear), matrix));
            }
        }
    }

    private static SpreadMethod Spread(string name) =>
        name.EndsWith("repeat", StringComparison.Ordinal) ? SpreadMethod.Repeat : name.EndsWith("reflect", StringComparison.Ordinal) ? SpreadMethod.Reflect : SpreadMethod.Pad;

    private static SKShaderTileMode Tile(SpreadMethod spread) => spread switch
    {
        SpreadMethod.Repeat => SKShaderTileMode.Repeat,
        SpreadMethod.Reflect => SKShaderTileMode.Mirror,
        _ => SKShaderTileMode.Clamp,
    };

    private static SKBlendMode Skia(BlendMode mode) => mode switch
    {
        BlendMode.Multiply => SKBlendMode.Multiply,
        BlendMode.Screen => SKBlendMode.Screen,
        BlendMode.Overlay => SKBlendMode.Overlay,
        BlendMode.Darken => SKBlendMode.Darken,
        BlendMode.Lighten => SKBlendMode.Lighten,
        _ => SKBlendMode.SrcOver,
    };

    // The background as Skia holds it, then the shader drawn over it: over the whole image, or through a path.
    private static byte[] Skia(PixelBuffer background, SKShader shader, BlendMode mode, float opacity, SKPath? path)
    {
        var info = new SKImageInfo(background.Width, background.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        Marshal.Copy(Premultiplied(background), 0, bitmap.GetPixels(), background.ByteLength);
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint
               {
                   IsAntialias = true, Shader = shader, BlendMode = Skia(mode),
                   Color = new SKColor(255, 255, 255, (byte)Math.Round(opacity * 255)),
               })
        {
            if (path is null)
                canvas.DrawRect(SKRect.Create(0, 0, Size, Size), paint);
            else
                canvas.DrawPath(path, paint);
        }

        var result = new byte[bitmap.ByteCount];
        Marshal.Copy(bitmap.GetPixels(), result, 0, result.Length);
        return result;
    }

    // An opaque background of every hue and lightness, so each blend mode works on light and dark colours.
    private static PixelBuffer Background()
    {
        var image = new PixelBuffer(Size, Size);
        for (var y = 0; y < Size; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < Size; x++)
            {
                row[x * 4] = (byte)x;
                row[x * 4 + 1] = (byte)y;
                row[x * 4 + 2] = (byte)((x * 7 + y * 3) % 256);
                row[x * 4 + 3] = 255;
            }
        }

        return image;
    }

    // A small tile with colour and alpha that change from pixel to pixel.
    private static PixelBuffer Tile()
    {
        var tile = new PixelBuffer(13, 9);
        for (var y = 0; y < tile.Height; y++)
        {
            var row = tile.Row(y);
            for (var x = 0; x < tile.Width; x++)
            {
                row[x * 4] = (byte)(x * 19);
                row[x * 4 + 1] = (byte)(255 - y * 28);
                row[x * 4 + 2] = (byte)((x + y) * 11);
                row[x * 4 + 3] = (byte)(90 + (x * y * 7) % 166);
            }
        }

        return tile;
    }

    private static byte[] Premultiplied(PixelBuffer image)
    {
        var pixels = image.Pixels;
        var result = new byte[pixels.Length];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var a = pixels[i + 3];
            for (var c = 0; c < 3; c++)
                result[i + c] = (byte)((pixels[i + c] * a + 127) / 255);
            result[i + 3] = a;
        }

        return result;
    }

    private static int Largest(byte[] actual, byte[] expected)
    {
        var largest = 0;
        for (var i = 0; i < actual.Length; i++)
            largest = Math.Max(largest, Math.Abs(actual[i] - expected[i]));
        return largest;
    }

    private static double Mean(byte[] actual, byte[] expected)
    {
        var total = 0L;
        for (var i = 0; i < actual.Length; i++)
            total += Math.Abs(actual[i] - expected[i]);
        return (double)total / actual.Length;
    }
}
