using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     A solid colour that does not replace what is under it, translucent or at an opacity below 1, is blended over a run of
///     fully covered opaque pixels many pixels at a time. It must paint the bytes the general path paints pixel by pixel for
///     the same colour. The background changes from pixel to pixel and from channel to channel, so a channel or a pixel put
///     back in the wrong place by the vector code shows.
/// </summary>
public class ASolidRunBlendsAsEachPixelDoesTests
{
    private const int Width = 300;
    private const int Height = 40;

    public static TheoryData<Rgba, float> Colours() => new()
    {
        { new Rgba(240, 170, 30, 200), 1f },
        { new Rgba(20, 90, 230), 0.6f },
    };

    [Theory]
    [MemberData(nameof(Colours))]
    public void A_run_of_a_solid_colour_paints_the_bytes_the_same_colour_as_a_gradient_paints(Rgba colour, float opacity)
    {
        // A gradient whose stops are both the colour shades every pixel with it, through the pixel-by-pixel path. The
        // rectangle's edges fall on pixel edges, so each row is one run of full coverage, 283 pixels: not a multiple of the
        // vector, so the tail is drawn too.
        var same = new LinearGradient(new Vector2(0, 0), new Vector2(Width, 0), [new GradientStop(0, colour), new GradientStop(1, colour)]);
        var rectangle = new VectorPath().AddRectangle(7, 5, 283, 30);
        using var solid = Background();
        using var shaded = Background();

        ImageDrawing.Fill(solid, rectangle, colour, opacity: opacity);
        ImageDrawing.Fill(shaded, rectangle, same, opacity: opacity);

        var painted = solid.Pixels.ToArray();
        painted.Should().Equal(shaded.Pixels.ToArray());
        using var untouched = Background();
        var background = untouched.Pixels.ToArray();
        painted.Where((value, i) => value != background[i]).Count().Should().BeGreaterThan(283 * 30 * 2, "the rectangle is drawn");
    }

    private static PixelBuffer Background()
    {
        var image = new PixelBuffer(Width, Height);
        var pixels = image.Pixels;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var pixel = i / 4;
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = ((byte)(pixel * 7), (byte)(pixel * 13 + 50), (byte)(pixel * 29 + 100), 255);
        }

        return image;
    }
}
