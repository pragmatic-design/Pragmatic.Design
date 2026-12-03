using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Tests.Fonts;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     Text set and drawn by <see cref="ImageDrawing.DrawText" /> against Skia setting the same font, unhinted, with the same
///     alignment and line spacing; its width against Skia's measure; kerning, a text watermark, and a font shared by threads.
/// </summary>
/// <remarks>
///     Skia's <c>DrawText</c> does not kern, so the comparisons with Skia set text with kerning off. Text is held as the line
///     of text in <see cref="GlyphOutlinesMatchFontToolsTests" /> is, to the SSIM of #987 and a mean of 1.5 steps: Skia draws
///     text darker than the paths of its glyphs.
/// </remarks>
public class TextMatchesSkiaTests
{
    private const int Width = 720;
    private const int Height = 220;
    private const string Sample = "Hamburgefonstiv ÄÖÜ àé 0123 Wy";

    [Fact]
    public void The_default_fonts_are_the_packaged_noto_sans()
    {
        Font.Default.Family.Should().Be("Noto Sans");
        Font.Default.Weight.Should().Be(400);
        Font.DefaultBold.Family.Should().Be("Noto Sans");
        Font.DefaultBold.Weight.Should().Be(700);
        Font.Default.Should().BeSameAs(Font.Default);
    }

    public static TheoryData<TextAlignment> Alignments() => new(TextAlignment.Left, TextAlignment.Center, TextAlignment.Right);

    [Theory]
    [MemberData(nameof(Alignments))]
    public void A_line_in_the_default_font_matches_skia_at_each_alignment(TextAlignment alignment)
    {
        var x = alignment switch { TextAlignment.Center => Width / 2f, TextAlignment.Right => Width - 10.5f, _ => 10.5f };
        var style = new TextStyle(Font.Default, 40) { Alignment = alignment, Kerning = false };
        using var image = White();

        ImageDrawing.DrawText(image, Sample, x, 80.25f, style, new Rgba(20, 30, 40));

        var expected = Skia(NotoSans(), 40, (canvas, font, paint) => canvas.DrawText(Sample, x, 80.25f, Skia(alignment), font, paint));
        AssertClose(image, expected, $"text {alignment}");
    }

    [Fact]
    public void Text_too_large_to_keep_as_masks_is_filled_as_one_path_and_matches_skia()
    {
        // Past 256 pixels to the em the glyphs are filled as a path; capitals without descenders fit the image.
        const string large = "HE";
        var style = new TextStyle(Font.Default, 300) { Kerning = false };
        using var image = White();

        ImageDrawing.DrawText(image, large, 10.5f, 216.25f, style, new Rgba(20, 30, 40));

        var expected = Skia(NotoSans(), 300, (canvas, font, paint) => canvas.DrawText(large, 10.5f, 216.25f, SKTextAlign.Left, font, paint));
        AssertClose(image, expected, "text at 300 pixels");
    }

    [Fact]
    public void Lines_are_a_line_height_apart_as_skia_spaces_them()
    {
        // Neither this font nor Noto Sans has a line gap (Skia's leading is 0 for both), so the gap is not exercised here.
        var bytes = File.ReadAllBytes(FontFiles.Regular);
        var style = new TextStyle(Font.FromBytes(bytes), 32) { Kerning = false };
        using var typeface = SKTypeface.FromData(SKData.CreateCopy(bytes));
        using var skFont = new SKFont(typeface, 32);
        var metrics = skFont.Metrics;
        var lineHeight = metrics.Descent - metrics.Ascent + metrics.Leading;
        string[] lines = ["First line of three", "the second, longer than the first", "and a third"];
        using var image = White();

        ImageDrawing.DrawText(image, string.Join("\r\n", lines), 12.5f, 50, style, new Rgba(20, 30, 40));

        var expected = Skia(bytes, 32, (canvas, font, paint) =>
        {
            for (var i = 0; i < lines.Length; i++)
                canvas.DrawText(lines[i], 12.5f, 50 + i * lineHeight, SKTextAlign.Left, font, paint);
        });
        AssertClose(image, expected, "three lines");
        var bounds = ImageDrawing.MeasureText(string.Join("\n", lines), style);
        bounds.Ascent.Should().BeApproximately(-metrics.Ascent, 0.01f);
        bounds.Height.Should().BeApproximately(-metrics.Ascent + 2 * lineHeight + metrics.Descent, 0.01f);
    }

    [Fact]
    public void Line_spacing_multiplies_the_distance_between_baselines()
    {
        const string text = "one\ntwo\nthree";
        var single = ImageDrawing.MeasureText(text, new TextStyle(Font.Default, 20));
        var spaced = ImageDrawing.MeasureText(text, new TextStyle(Font.Default, 20) { LineSpacing = 1.5f });
        var font = Font.Default.Parsed;
        var lineHeight = (font.Ascender - font.Descender + font.LineGap) * 20f / font.UnitsPerEm;

        (spaced.Height - single.Height).Should().BeApproximately(2 * 0.5f * lineHeight, 0.001f);
    }

    [Fact]
    public void A_line_is_as_wide_as_skia_measures_it()
    {
        using var typeface = SKTypeface.FromData(SKData.CreateCopy(NotoSans()));
        using var skFont = new SKFont(typeface, 37) { Subpixel = true, LinearMetrics = true, Hinting = SKFontHinting.None };

        var bounds = ImageDrawing.MeasureText(Sample, new TextStyle(Font.Default, 37) { Kerning = false });

        bounds.Width.Should().BeApproximately(skFont.MeasureText(Sample), 0.01f);
    }

    [Fact]
    public void Kerning_moves_a_pair_by_the_fonts_kerning()
    {
        var kerned = ImageDrawing.MeasureText("AV", new TextStyle(Font.Default, 100));
        var plain = ImageDrawing.MeasureText("AV", new TextStyle(Font.Default, 100) { Kerning = false });
        var font = Font.Default.Parsed;
        var pair = font.Kerning(font.GlyphId('A'), font.GlyphId('V')) * 100f / font.UnitsPerEm;

        pair.Should().BeLessThan(0, "Noto Sans pulls A and V together");
        kerned.Width.Should().BeApproximately(plain.Width + pair, 0.001f);
    }

    [Fact]
    public void A_text_watermark_sits_inside_its_margin_at_its_corner()
    {
        using var image = White();
        var style = new TextStyle(Font.DefaultBold, 30);
        var bounds = ImageDrawing.MeasureText("© Pragmatic", style);

        ImageDrawing.WatermarkText(image, "© Pragmatic", style, new Rgba(200, 0, 0), WatermarkPosition.BottomRight, 16, 0.8f);

        var (left, top, right, bottom) = Inked(image);
        right.Should().BeLessThan(Width - 16);
        bottom.Should().BeLessThan(Height - 16);
        left.Should().BeGreaterThanOrEqualTo(Width - 16 - (int)Math.Ceiling(bounds.Width));
        top.Should().BeGreaterThanOrEqualTo(Height - 16 - (int)Math.Ceiling(bounds.Height));
    }

    [Fact]
    public void A_font_shared_by_threads_draws_what_it_draws_alone()
    {
        var font = Font.FromFile(FontFiles.Cff);
        var style = new TextStyle(font, 28);
        using var alone = White();
        ImageDrawing.DrawText(alone, Sample, 10, 60, style, new Rgba(0, 0, 0));
        var expected = alone.Pixels.ToArray();

        var shared = Font.FromFile(FontFiles.Cff);
        var results = new byte[8][];
        Parallel.For(0, results.Length, i =>
        {
            using var image = White();
            ImageDrawing.DrawText(image, Sample, 10, 60, style with { Font = shared }, new Rgba(0, 0, 0));
            results[i] = image.Pixels.ToArray();
        });

        foreach (var result in results)
            result.Should().Equal(expected);
    }

    [Fact]
    public void A_cff_font_draws_text_as_skia_does()
    {
        var style = new TextStyle(Font.FromFile(FontFiles.Cff), 40) { Kerning = false };
        using var image = White();

        ImageDrawing.DrawText(image, Sample, 10.5f, 80.25f, style, new Rgba(20, 30, 40));

        var expected = Skia(File.ReadAllBytes(FontFiles.Cff), 40, (canvas, font, paint) => canvas.DrawText(Sample, 10.5f, 80.25f, SKTextAlign.Left, font, paint));
        AssertClose(image, expected, "cff text");
    }

    [Fact]
    public void Bytes_that_are_not_a_font_and_a_style_out_of_range_are_refused()
    {
        using var image = White();
        Assert.Throws<ArgumentException>(() => Font.FromBytes(new byte[64]));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageDrawing.DrawText(image, "x", 1, 1, new TextStyle(Font.Default, 0), Rgba.Black));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageDrawing.DrawText(image, "x", 1, 1, new TextStyle(Font.Default, 10) { LineSpacing = -1 }, Rgba.Black));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageDrawing.DrawText(image, "x", 1, 1, new TextStyle(Font.Default, 10) { Alignment = (TextAlignment)7 }, Rgba.Black));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageDrawing.DrawText(image, "x", float.NaN, 1, new TextStyle(Font.Default, 10), Rgba.Black));
    }

    private static byte[] NotoSans()
    {
        using var stream = typeof(Font).Assembly.GetManifestResourceStream("Pragmatic.Imaging.Codecs.Fonts.NotoSans-Regular.ttf")!;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static SKTextAlign Skia(TextAlignment alignment) => alignment switch
    {
        TextAlignment.Center => SKTextAlign.Center,
        TextAlignment.Right => SKTextAlign.Right,
        _ => SKTextAlign.Left,
    };

    private static byte[] Skia(byte[] fontBytes, float size, Action<SKCanvas, SKFont, SKPaint> draw)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        using (var typeface = SKTypeface.FromData(SKData.CreateCopy(fontBytes)))
        using (var font = new SKFont(typeface, size) { Hinting = SKFontHinting.None, Subpixel = true, LinearMetrics = true, Edging = SKFontEdging.Antialias })
        using (var paint = new SKPaint { IsAntialias = true, Color = new SKColor(20, 30, 40) })
        {
            canvas.Clear(SKColors.White);
            draw(canvas, font, paint);
        }

        var result = new byte[bitmap.ByteCount];
        Marshal.Copy(bitmap.GetPixels(), result, 0, result.Length);
        return result;
    }

    private static void AssertClose(PixelBuffer image, byte[] expected, string name)
    {
        var actual = image.Pixels.ToArray();
        VisualComparison.AssertSimilar(new RgbaImage(Width, Height, actual), new RgbaImage(Width, Height, expected),
            new VisualThresholds { MinSsimLuma = 0.98 }, name);
        var total = 0L;
        for (var i = 0; i < actual.Length; i++)
            total += Math.Abs(actual[i] - expected[i]);
        ((double)total / actual.Length).Should().BeLessThanOrEqualTo(1.5, name);
    }

    private static (int Left, int Top, int Right, int Bottom) Inked(PixelBuffer image)
    {
        var (left, top, right, bottom) = (int.MaxValue, int.MaxValue, -1, -1);
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < image.Width; x++)
            {
                if (row[x * 4 + 1] == 255)
                    continue;
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
            }
        }

        return (left, top, right, bottom);
    }

    private static PixelBuffer White()
    {
        var image = new PixelBuffer(Width, Height);
        image.Pixels.Fill(255);
        return image;
    }
}
