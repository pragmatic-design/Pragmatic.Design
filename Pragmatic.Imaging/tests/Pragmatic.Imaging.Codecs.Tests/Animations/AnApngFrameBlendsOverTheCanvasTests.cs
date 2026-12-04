using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Animations;

/// <summary>
///     Blend <c>OVER</c> of an APNG frame, against values worked out by hand from the PNG specification's "over" of
///     straight alpha: with a and A the frame's and the canvas's alpha in 0 to 1, alpha a + A(1 - a) and each colour
///     (c a + C A (1 - a)) over that alpha, rounded. The reference files only blend opaque pixels, since Pillow's reader
///     pastes through the alpha mask and gets a translucent one wrong, so the partial cases are fixed here.
/// </summary>
public class AnApngFrameBlendsOverTheCanvasTests
{
    [Theory]
    // Half-covering red-orange over opaque blue: 200 x 128/255 = 100.39, 100 x 128/255 = 50.20, 255 x 127/255 = 127.
    [InlineData(new byte[] { 200, 100, 0, 128 }, new byte[] { 0, 0, 255, 255 }, new byte[] { 100, 50, 127, 255 })]
    // A quarter of red over half blue: alpha 64 + 128 x 191/255 = 159.88; red 255 x 64/159.88 = 102.08;
    // blue 255 x 128 x 191/255 / 159.88 = 152.92.
    [InlineData(new byte[] { 255, 0, 0, 64 }, new byte[] { 0, 0, 255, 128 }, new byte[] { 102, 0, 153, 160 })]
    // Over a transparent canvas the frame's pixel stays as it is.
    [InlineData(new byte[] { 30, 90, 200, 140 }, new byte[] { 9, 9, 9, 0 }, new byte[] { 30, 90, 200, 140 })]
    // A transparent frame pixel leaves the canvas; an opaque one replaces it.
    [InlineData(new byte[] { 255, 255, 255, 0 }, new byte[] { 10, 20, 30, 77 }, new byte[] { 10, 20, 30, 77 })]
    [InlineData(new byte[] { 1, 2, 3, 255 }, new byte[] { 10, 20, 30, 77 }, new byte[] { 1, 2, 3, 255 })]
    public void A_pixel_is_composed_with_straight_alpha_and_rounded(byte[] frame, byte[] canvas, byte[] expected)
    {
        ApngBlend.Over(frame, canvas);

        canvas.Should().Equal(expected);
    }
}
