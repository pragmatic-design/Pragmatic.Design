using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Tests.Fonts;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     Text is painted from the coverage its font keeps of each glyph. A solid colour on 8-bit RGBA by source-over takes a
///     path of its own, which must paint the bytes the general path paints for the same colour; and a font that has dropped
///     its masks, past its budget, must draw what a fresh font draws.
/// </summary>
public class GlyphMasksPaintAsTheirOutlinesTests
{
    private const int Width = 360;
    private const int Height = 120;
    private const string Sample = "Hamburgefonstiv ÄÖÜ 0123 Wy";
    private static readonly Rgba Ink = new(20, 30, 40, 220);

    public static TheoryData<byte, bool> Backgrounds() => new()
    {
        { 255, false },
        { 128, false },
        { 255, true },
    };

    [Theory]
    [MemberData(nameof(Backgrounds))]
    public void A_solid_colour_paints_the_bytes_the_same_colour_as_a_gradient_paints(byte backgroundAlpha, bool clipped)
    {
        // A gradient whose stops are both the colour shades every pixel with it, through the general path.
        var same = new LinearGradient(new Vector2(0, 0), new Vector2(Width, 0), [new GradientStop(0, Ink), new GradientStop(1, Ink)]);
        using var clip = clipped ? ClipMask.FromPath(Width, Height, new VectorPath().AddEllipse(180.3f, 60.6f, 150.2f, 40.7f)) : null;
        using var solid = Background(backgroundAlpha);
        using var shaded = Background(backgroundAlpha);
        var style = new TextStyle(Font.Default, 30) { Kerning = false };

        ImageDrawing.DrawText(solid, Sample, 10.3f, 70.6f, style, Ink, opacity: 0.9f, clip: clip);
        ImageDrawing.DrawText(shaded, Sample, 10.3f, 70.6f, style, same, opacity: 0.9f, clip: clip);

        var painted = solid.Pixels.ToArray();
        painted.Should().Equal(shaded.Pixels.ToArray());
        using var untouched = Background(backgroundAlpha);
        var background = untouched.Pixels.ToArray();
        painted.Where((value, i) => value != background[i]).Count().Should().BeGreaterThan(1000, "the text is drawn");
    }

    [Fact]
    public void A_font_past_its_budget_draws_what_a_fresh_font_draws()
    {
        var bytes = File.ReadAllBytes(FontFiles.Regular);
        var used = Font.FromBytes(bytes);
        using (var scratch = new PixelBuffer(Width, Height))
        {
            // Large sizes at every quarter-pixel position fill the font's budget several times over.
            for (var size = 120; size <= 256; size += 4)
                for (var quarter = 0; quarter < 4; quarter++)
                    ImageDrawing.DrawText(scratch, Sample, 5 + quarter / 4f, 100, new TextStyle(used, size), Rgba.Black);
        }

        used.KeptMaskBytes.Should().BeGreaterThan(0);
        used.KeptMaskBytes.Should().BeLessThanOrEqualTo(Font.MaskBudget);

        using var fromUsed = Background(255);
        using var fromFresh = Background(255);
        ImageDrawing.DrawText(fromUsed, Sample, 10.3f, 70.6f, new TextStyle(used, 30), Rgba.Black);
        ImageDrawing.DrawText(fromFresh, Sample, 10.3f, 70.6f, new TextStyle(Font.FromBytes(bytes), 30), Rgba.Black);

        fromUsed.Pixels.ToArray().Should().Equal(fromFresh.Pixels.ToArray());
    }

    private static PixelBuffer Background(byte alpha)
    {
        var image = new PixelBuffer(Width, Height);
        var pixels = image.Pixels;
        for (var i = 0; i < pixels.Length; i += 4)
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (240, 230, 200, alpha);
        return image;
    }
}
