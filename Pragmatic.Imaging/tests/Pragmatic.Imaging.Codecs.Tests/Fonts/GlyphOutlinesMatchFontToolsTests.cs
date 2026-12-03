using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Codecs.Tests.Fonts;

/// <summary>
///     Glyph outlines, TrueType and CFF, against fontTools, which read the same fonts in
///     <c>scripts/visual-references.py fonts</c>: each glyph's bounds and signed area in font units must be fontTools'. The
///     CFF font is subroutinized, so its charstrings call local subroutines. Then a line of text in each kind of font, drawn
///     by Skia as text and by this code from its outlines, against each other.
/// </summary>
/// <remarks>
///     <para>
///         fontTools is the oracle for the geometry, not Skia: Skia reads outlines through FreeType at a fixed size and
///         rounds them to 1/64 of a pixel there, and writes some quadratics as other segments. DejaVu Sans's glyph 112 comes
///         out of Skia with its widest point at 1768 units where the font, fontTools and this code put it at 1765.
///     </para>
///     <para>
///         The outline here is cut into lines 0.01 font units from the curve; the bounds of those lines are within that of
///         the curve's, and their area short of the curve's by that times the perimeter, a few parts in ten thousand.
///     </para>
///     <para>
///         The line of text is held to the SSIM of #987 against Skia's text, and to a mean difference of 1.5 steps a sample:
///         Skia draws text darker than the same glyphs' paths (measured 1.30 steps a sample apart, Skia against itself); this
///         code is 1.18 from its text.
///     </para>
/// </remarks>
public class GlyphOutlinesMatchFontToolsTests
{
    private const float Size = 48;
    private const float Tolerance = 0.01f;
    private const float BoundsSlack = 0.02f;
    private const double RelativeArea = 0.001;

    public static TheoryData<string> FixtureFonts() => new(FontFiles.Regular, FontFiles.Bold, FontFiles.Cff);

    [Theory]
    [MemberData(nameof(FixtureFonts))]
    public void Every_glyph_has_the_bounds_and_area_fonttools_reads(string path)
    {
        var font = TrueTypeFont.Parse(File.ReadAllBytes(path));
        var reference = JsonSerializer.Deserialize<double[]?[]>(File.ReadAllText(Path.ChangeExtension(path, ".outlines.json")))!;
        var drawn = 0;
        for (var glyph = 0; glyph < reference.Length; glyph++)
        {
            var outline = new VectorPath();
            font.AppendOutline((ushort)glyph, outline, Matrix3x2.Identity);
            var geometry = new Geometry();
            PathFlattener.Flatten(outline, Tolerance, geometry);
            var expected = reference[glyph];
            if (expected is null)
            {
                geometry.Lines.Should().Be(0, $"glyph {glyph} has no contours");
                continue;
            }

            var because = $"glyph {glyph} of {Path.GetFileName(path)}";
            Math.Abs(geometry.MinX - expected[0]).Should().BeLessThanOrEqualTo(BoundsSlack, because);
            Math.Abs(geometry.MinY - expected[1]).Should().BeLessThanOrEqualTo(BoundsSlack, because);
            Math.Abs(geometry.MaxX - expected[2]).Should().BeLessThanOrEqualTo(BoundsSlack, because);
            Math.Abs(geometry.MaxY - expected[3]).Should().BeLessThanOrEqualTo(BoundsSlack, because);
            Math.Abs(geometry.Area - expected[4]).Should().BeLessThanOrEqualTo(RelativeArea * Math.Abs(expected[4]) + 1, because);
            drawn++;
        }

        drawn.Should().BeGreaterThan(reference.Length / 2, "most glyphs have an outline");
    }

    public static TheoryData<string> TextFonts() => new(FontFiles.Regular, FontFiles.Cff);

    [Theory]
    [MemberData(nameof(TextFonts))]
    public void A_line_of_text_drawn_from_its_outlines_matches_skias_text(string fontPath)
    {
        const int width = 640;
        const int height = 80;
        const string text = "Hamburgefonstiv ÄÖÜ àé 0123 (AV) Wy";
        var bytes = File.ReadAllBytes(fontPath);
        var font = TrueTypeFont.Parse(bytes);
        using var image = new PixelBuffer(width, height);
        image.Pixels.Fill(255);
        var scale = Size / font.UnitsPerEm;
        var path = new VectorPath();
        var x = 10f;
        foreach (var rune in text.EnumerateRunes())
        {
            var glyph = font.GlyphId(rune.Value);
            font.AppendOutline(glyph, path, new Matrix3x2(scale, 0, 0, -scale, x, 60));
            x += font.AdvanceWidth(glyph) * scale;
        }

        ImageDrawing.Fill(image, path, new Rgba(20, 30, 40));

        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        using (var typeface = SKTypeface.FromData(SKData.CreateCopy(bytes)))
        using (var skFont = new SKFont(typeface, Size) { Hinting = SKFontHinting.None, Subpixel = true, LinearMetrics = true, Edging = SKFontEdging.Antialias })
        using (var paint = new SKPaint { IsAntialias = true, Color = new SKColor(20, 30, 40) })
        {
            canvas.Clear(SKColors.White);
            canvas.DrawText(text, 10, 60, SKTextAlign.Left, skFont, paint);
        }

        var expected = new byte[bitmap.ByteCount];
        Marshal.Copy(bitmap.GetPixels(), expected, 0, expected.Length);
        var actual = image.Pixels.ToArray();
        VisualComparison.AssertSimilar(new RgbaImage(width, height, actual), new RgbaImage(width, height, expected),
            new VisualThresholds { MinSsimLuma = 0.98 }, "text from outlines");
        var total = 0L;
        for (var i = 0; i < actual.Length; i++)
            total += Math.Abs(actual[i] - expected[i]);
        ((double)total / actual.Length).Should().BeLessThanOrEqualTo(1.5);
    }

    // The bounds and the signed area of the lines a path is cut into, with y up as the font has it.
    private sealed class Geometry : ILineSink
    {
        public float MinX { get; private set; } = float.MaxValue;

        public float MinY { get; private set; } = float.MaxValue;

        public float MaxX { get; private set; } = float.MinValue;

        public float MaxY { get; private set; } = float.MinValue;

        public double Area { get; private set; }

        public int Lines { get; private set; }

        public void Add(Vector2 from, Vector2 to)
        {
            Lines++;
            Area += ((double)from.X * to.Y - (double)to.X * from.Y) / 2;
            MinX = Math.Min(MinX, Math.Min(from.X, to.X));
            MinY = Math.Min(MinY, Math.Min(from.Y, to.Y));
            MaxX = Math.Max(MaxX, Math.Max(from.X, to.X));
            MaxY = Math.Max(MaxY, Math.Max(from.Y, to.Y));
        }
    }
}
