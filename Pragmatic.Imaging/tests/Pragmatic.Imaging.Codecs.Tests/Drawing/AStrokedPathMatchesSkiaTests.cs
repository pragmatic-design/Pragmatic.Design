using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     Stroked paths against Skia's anti-aliased stroke, the oracle: each scene is built once as a <see cref="VectorPath" />
///     and once for Skia from the same calls, stroked with the same width, join, cap, miter limit and dashes over white, and
///     the two compared premultiplied, as Skia holds them.
/// </summary>
/// <remarks>
///     <para>
///         As for fills (<see cref="AFilledPathMatchesSkiaTests" />), Skia samples its coverage and this code takes the
///         exact area, so a scene is held to the SSIM of #987, 0.98 (the lowest measured is 0.9978), and to a mean
///         difference of 0.25 steps a sample (the highest measured is 0.227, the dashes along the ellipse, which Skia
///         measures along its own coarser lines), not to the largest difference. Each scene is also held against itself
///         drawn with curves and arcs cut 100 times finer, where the largest difference is bounded by the tolerance, 36
///         steps as for fills (the largest measured is 29).
///     </para>
///     <para>
///         Where a stroke overlaps itself, its rows are drawn by the exact area of the union (#1098), and the two scenes
///         that overlap are held to the largest difference of the solid scenes that do not, 38 steps: summing the
///         overlapping areas had put them at 111 on the line that comes back along itself and 40 on the star. Dashes along
///         a curve differ by up to 163 steps where a dash ends: the two measure its length along different lines.
///     </para>
/// </remarks>
public class AStrokedPathMatchesSkiaTests
{
    private const int Size = 256;
    private const double MinSsim = 0.98;
    private const double Mean = 0.25;
    private const float FineTolerance = 0.001f;
    private const int CurveWorst = 36;

    // The largest difference from Skia of the solid scenes that do not overlap themselves: Skia's sampling, not this code.
    private const int SolidWorst = 38;

    public static TheoryData<string> Scenes() => new(SceneNames);

    private static readonly string[] SceneNames =
    [
        "zigzag-miter-butt", "zigzag-round-round", "zigzag-bevel-square", "sharp-miter-limited", "sharp-miter-kept", "star-closed",
        "curves-round", "ellipse-hairline", "thin-diagonal", "dashes-butt", "dashes-round-offset", "dashes-odd", "dots", "reversal",
    ];

    [Theory]
    [MemberData(nameof(Scenes))]
    public void A_scene_over_white_matches_skia(string scene)
    {
        using var image = White();
        using var path = Build(scene, out var style);
        using var skiaPath = path.Skia(FillRule.NonZero);
        var expected = Skia(image, skiaPath, Colour, style);

        ImageDrawing.Stroke(image, path.Ours, Colour, style);

        var actual = image.Pixels.ToArray();
        VisualComparison.AssertSimilar(new RgbaImage(Size, Size, actual), new RgbaImage(Size, Size, expected),
            new VisualThresholds { MinSsimLuma = MinSsim }, $"stroke {scene}");
        MeanDifference(actual, expected).Should().BeLessThanOrEqualTo(Mean, scene);
        actual.Should().NotEqual(White().Pixels.ToArray(), "the stroke drew something");
    }

    [Theory]
    [InlineData("reversal")]
    [InlineData("star-closed")]
    public void A_stroke_that_overlaps_itself_is_as_close_to_skia_as_one_that_does_not(string scene)
    {
        using var image = White();
        using var path = Build(scene, out var style);
        using var skiaPath = path.Skia(FillRule.NonZero);
        var expected = Skia(image, skiaPath, Colour, style);

        ImageDrawing.Stroke(image, path.Ours, Colour, style);

        VisualComparison.AssertSimilar(new RgbaImage(Size, Size, image.Pixels.ToArray()), new RgbaImage(Size, Size, expected),
            new VisualThresholds { MinSsimLuma = MinSsim, MaxAbsolute = SolidWorst }, $"stroke {scene}");
    }

    [Theory]
    [MemberData(nameof(Scenes))]
    public void A_scene_strays_from_its_fine_drawing_by_no_more_than_the_curve_tolerance(string scene)
    {
        using var image = White();
        using var fine = White();
        using var path = Build(scene, out var style);

        ImageDrawing.Stroke(image, path.Ours, Colour, style);
        ImageDrawing.StrokeWithin(fine, path.Ours, Colour, style, FineTolerance);

        VisualComparison.AssertSimilar(new RgbaImage(Size, Size, image.Pixels.ToArray()), new RgbaImage(Size, Size, fine.Pixels.ToArray()),
            new VisualThresholds { MaxAbsolute = CurveWorst }, $"stroke {scene} against its fine drawing");
    }

    [Fact]
    public void A_style_outside_its_range_is_refused()
    {
        using var image = new PixelBuffer(8, 8);
        var path = new VectorPath().MoveTo(1, 1).LineTo(6, 6);

        foreach (var style in (StrokeStyle[])
                 [
                     new(0), new(-1), new(float.NaN), new(float.PositiveInfinity), new(2) { MiterLimit = 0.5f },
                     new(2) { Join = (LineJoin)3 }, new(2) { Cap = (LineCap)3 }, new(2) { Dashes = [3, -1] },
                     new(2) { Dashes = [0, 0] }, new(2) { Dashes = [float.NaN] }, new(2) { Dashes = [2], DashOffset = float.NaN },
                 ])
            Assert.Throws<ArgumentOutOfRangeException>(() => ImageDrawing.Stroke(image, path, Rgba.Black, style));
    }

    [Fact]
    public void A_lone_move_or_a_transparent_colour_draws_nothing()
    {
        using var image = White();
        var before = image.Pixels.ToArray();

        ImageDrawing.Stroke(image, new VectorPath().MoveTo(100, 100), Colour, new StrokeStyle(20) { Cap = LineCap.Round });
        ImageDrawing.Stroke(image, new VectorPath().MoveTo(10, 10).LineTo(200, 200), Rgba.Transparent, new StrokeStyle(20));
        ImageDrawing.Stroke(image, new VectorPath().MoveTo(100, 100).LineTo(100, 100), Colour, new StrokeStyle(20));

        image.Pixels.ToArray().Should().Equal(before, "a lone move, a transparent colour and a butt-capped point draw nothing");
    }

    private static readonly Rgba Colour = new(20, 60, 160);

    private static TwinPath Build(string scene, out StrokeStyle style)
    {
        var path = new TwinPath();
        switch (scene)
        {
            case "zigzag-miter-butt":
            case "zigzag-round-round":
            case "zigzag-bevel-square":
                path.MoveTo(20.3f, 200.6f).LineTo(70.2f, 60.4f).LineTo(120.7f, 190.1f).LineTo(170.4f, 50.8f).LineTo(230.6f, 180.3f);
                style = scene switch
                {
                    "zigzag-miter-butt" => new StrokeStyle(14) { Join = LineJoin.Miter, Cap = LineCap.Butt },
                    "zigzag-round-round" => new StrokeStyle(14) { Join = LineJoin.Round, Cap = LineCap.Round },
                    _ => new StrokeStyle(14) { Join = LineJoin.Bevel, Cap = LineCap.Square },
                };
                break;
            case "sharp-miter-limited":
            case "sharp-miter-kept":
                // An angle of 17.3 degrees between the two lines: its miter is 1 / sin(8.65°), 6.6 times the width, past the
                // default limit of 4 and within 10.
                path.MoveTo(30.4f, 60.2f).LineTo(220.3f, 128.7f).LineTo(30.8f, 120.5f);
                style = new StrokeStyle(10) { MiterLimit = scene == "sharp-miter-kept" ? 10 : 4 };
                break;
            case "star-closed":
                for (var i = 0; i < 5; i++)
                {
                    var angle = -MathF.PI / 2 + i * 4 * MathF.PI / 5;
                    var (x, y) = (128.3f + 100 * MathF.Cos(angle), 130.6f + 100 * MathF.Sin(angle));
                    if (i == 0)
                        path.MoveTo(x, y);
                    else
                        path.LineTo(x, y);
                }

                path.Close();
                style = new StrokeStyle(9);
                break;
            case "curves-round":
                path.MoveTo(20.2f, 220.4f).CubicTo(40.6f, 20.3f, 200.1f, 30.8f, 150.5f, 150.2f).QuadraticTo(120.3f, 230.6f, 230.7f, 230.1f)
                    .ArcTo(60, 40, 20, false, false, 200.4f, 60.3f);
                style = new StrokeStyle(7.5f) { Join = LineJoin.Round, Cap = LineCap.Round };
                break;
            case "ellipse-hairline":
                path.Ellipse(128.4f, 128.7f, 100.3f, 60.6f);
                style = new StrokeStyle(1.2f);
                break;
            case "thin-diagonal":
                path.MoveTo(10.3f, 20.6f).LineTo(240.7f, 200.2f);
                style = new StrokeStyle(0.6f);
                break;
            case "dashes-butt":
                path.MoveTo(20.3f, 40.6f).LineTo(230.2f, 60.4f).LineTo(60.7f, 210.3f);
                style = new StrokeStyle(8) { Dashes = [20, 10] };
                break;
            case "dashes-round-offset":
                path.Ellipse(128.4f, 128.7f, 90.3f, 70.6f);
                style = new StrokeStyle(6) { Cap = LineCap.Round, Dashes = [15, 5, 3, 5], DashOffset = 7 };
                break;
            case "dashes-odd":
                path.MoveTo(20.3f, 128.6f).CubicTo(80.2f, 10.4f, 170.6f, 250.3f, 236.1f, 128.2f);
                style = new StrokeStyle(5) { Cap = LineCap.Square, Dashes = [12, 6, 2] };
                break;
            case "dots":
                path.MoveTo(60.5f, 60.5f).LineTo(60.5f, 60.5f).MoveTo(180.3f, 120.7f).LineTo(180.3f, 120.7f);
                style = new StrokeStyle(20) { Cap = LineCap.Round };
                break;
            case "reversal":
                // A line that goes out and comes straight back along itself: the turn is half a circle, joined round.
                path.MoveTo(40.5f, 60.5f).LineTo(200.5f, 160.5f).LineTo(120.5f, 110.5f);
                style = new StrokeStyle(16) { Join = LineJoin.Round, Cap = LineCap.Butt };
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scene), scene, "No such scene.");
        }

        return path;
    }

    private static byte[] Skia(PixelBuffer background, SKPath path, Rgba colour, StrokeStyle style)
    {
        var info = new SKImageInfo(background.Width, background.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        Marshal.Copy(background.Pixels.ToArray(), 0, bitmap.GetPixels(), background.ByteLength);
        var dashes = style.Dashes.Count % 2 == 0 ? style.Dashes.ToArray() : [.. style.Dashes, .. style.Dashes];
        using (var canvas = new SKCanvas(bitmap))
        using (var effect = dashes.Length > 0 ? SKPathEffect.CreateDash(dashes, style.DashOffset) : null)
        using (var paint = new SKPaint
               {
                   IsAntialias = true,
                   Style = SKPaintStyle.Stroke,
                   StrokeWidth = style.Width,
                   StrokeMiter = style.MiterLimit,
                   StrokeJoin = style.Join switch { LineJoin.Round => SKStrokeJoin.Round, LineJoin.Bevel => SKStrokeJoin.Bevel, _ => SKStrokeJoin.Miter },
                   StrokeCap = style.Cap switch { LineCap.Round => SKStrokeCap.Round, LineCap.Square => SKStrokeCap.Square, _ => SKStrokeCap.Butt },
                   PathEffect = effect,
                   Color = new SKColor(colour.R, colour.G, colour.B, colour.A),
               })
            canvas.DrawPath(path, paint);

        var result = new byte[bitmap.ByteCount];
        Marshal.Copy(bitmap.GetPixels(), result, 0, result.Length);
        return result;
    }

    private static double MeanDifference(byte[] actual, byte[] expected)
    {
        var total = 0L;
        for (var i = 0; i < actual.Length; i++)
            total += Math.Abs(actual[i] - expected[i]);
        return (double)total / actual.Length;
    }

    private static PixelBuffer White()
    {
        var image = new PixelBuffer(Size, Size);
        image.Pixels.Fill(255);
        return image;
    }
}
