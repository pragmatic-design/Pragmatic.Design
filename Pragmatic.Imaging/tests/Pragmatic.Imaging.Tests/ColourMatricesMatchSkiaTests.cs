using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Testing.Assertions;
using SkiaSharp;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     Saturation, hue rotation, sepia, inversion and tint against Skia's colour-matrix filter, the oracle, given the same
///     matrix from the CSS Filter Effects specification and the same photographs. Tolerance: one 8-bit step on any channel,
///     since Skia rounds its own way. Then the same results from 16-bit and float pixels, alpha kept, and arguments refused.
/// </summary>
public class ColourMatricesMatchSkiaTests
{
    private static readonly string Photographs = Path.Combine(AppContext.BaseDirectory, "References", "Photographs");

    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (var photo in new[] { "astronaut.png", "coffee.png" })
        {
            foreach (var operation in new[] { "saturate 0", "saturate 0.4", "saturate 2.5", "hue 90", "hue -150", "sepia 1", "sepia 0.35",
                                              "invert", "tint 1", "tint 0.6" })
                data.Add(photo, operation);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Each_matches_skias_colour_matrix_within_one_step(string photo, string operation)
    {
        using var image = PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Photographs, photo)));
        var source = image.Pixels.ToArray();

        Apply(image, operation);
        var expected = Skia(source, image.Width, image.Height, Matrix(operation));

        var actual = image.Pixels;
        var worst = 0;
        for (var i = 0; i < actual.Length; i++)
            worst = Math.Max(worst, Math.Abs(actual[i] - expected[i]));
        worst.Should().BeLessThanOrEqualTo(1, $"{operation} on {photo}");
    }

    [Theory]
    [InlineData("saturate 2.5")]
    [InlineData("hue -150")]
    [InlineData("sepia 0.35")]
    [InlineData("invert")]
    [InlineData("tint 0.6")]
    public void An_image_whose_pixels_are_not_a_multiple_of_eight_matches_too(string operation)
    {
        // 13 × 11 pixels: the eight-pixel vector steps leave a remainder for the scalar path.
        using var photo = PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Photographs, "chelsea.png")));
        using var image = PixelGeometry.Crop(photo, 100, 60, 13, 11);
        var source = image.Pixels.ToArray();

        Apply(image, operation);
        var expected = Skia(source, image.Width, image.Height, Matrix(operation));

        var actual = image.Pixels;
        for (var i = 0; i < actual.Length; i++)
            Math.Abs(actual[i] - expected[i]).Should().BeLessThanOrEqualTo(1, $"{operation} at byte {i}");
    }

    [Theory]
    [InlineData("saturate 2.5")]
    [InlineData("hue 90")]
    [InlineData("sepia 1")]
    [InlineData("invert")]
    [InlineData("tint 0.6")]
    public void Sixteen_bit_and_float_pixels_give_the_eight_bit_result(string operation)
    {
        using var eight = PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Photographs, "chelsea.png")));
        using var sixteen = new PixelBuffer(eight.Width, eight.Height, PixelFormat.Rgba16);
        using var single = new PixelBuffer(eight.Width, eight.Height, PixelFormat.RgbaFloat);
        var words = MemoryMarshal.Cast<byte, ushort>(sixteen.Pixels);
        var floats = MemoryMarshal.Cast<byte, float>(single.Pixels);
        for (var i = 0; i < eight.Pixels.Length; i++)
        {
            words[i] = (ushort)(eight.Pixels[i] * 257);
            floats[i] = eight.Pixels[i] / 255f;
        }

        Apply(eight, operation);
        Apply(sixteen, operation);
        Apply(single, operation);

        for (var i = 0; i < eight.Pixels.Length; i++)
        {
            Math.Abs(words[i] / 257f - eight.Pixels[i]).Should().BeLessThanOrEqualTo(1f, $"16-bit {operation} at byte {i}");
            Math.Abs(Math.Clamp(floats[i], 0f, 1f) * 255f - eight.Pixels[i]).Should().BeLessThanOrEqualTo(1f, $"float {operation} at byte {i}");
        }
    }

    [Theory]
    [InlineData("saturate 2.5")]
    [InlineData("sepia 1")]
    [InlineData("invert")]
    [InlineData("tint 1")]
    public void Alpha_is_kept(string operation)
    {
        using var image = new PixelBuffer(16, 1);
        for (var x = 0; x < 16; x++)
            new[] { (byte)(x * 16), (byte)200, (byte)(255 - x * 16), (byte)(x * 17) }.CopyTo(image.Pixels.Slice(x * 4, 4));

        Apply(image, operation);

        for (var x = 0; x < 16; x++)
            image.Pixels[x * 4 + 3].Should().Be((byte)(x * 17));
    }

    [Fact]
    public void An_argument_outside_its_range_is_refused()
    {
        using var image = new PixelBuffer(1, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => ColourMatrix.Saturate(image, -0.1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColourMatrix.Saturate(image, float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColourMatrix.HueRotate(image, float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColourMatrix.Sepia(image, 1.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColourMatrix.Tint(image, 1, 2, 3, -1f));
    }

    private static readonly (byte R, byte G, byte B) TintColour = (230, 120, 40);

    private static void Apply(PixelBuffer image, string operation)
    {
        var (name, amount) = Parse(operation);
        switch (name)
        {
            case "saturate": ColourMatrix.Saturate(image, amount); break;
            case "hue": ColourMatrix.HueRotate(image, amount); break;
            case "sepia": ColourMatrix.Sepia(image, amount); break;
            case "invert": ColourMatrix.Invert(image); break;
            case "tint": ColourMatrix.Tint(image, TintColour.R, TintColour.G, TintColour.B, amount); break;
        }
    }

    // The matrix as Skia takes it: four rows of five, red, green, blue, alpha, then a translation in 0..1. Written here from
    // the specification, not from the code under test.
    private static float[] Matrix(string operation)
    {
        var (name, a) = Parse(operation);
        float[] rgb;
        float offset = 0;
        switch (name)
        {
            case "saturate":
                rgb = [0.213f + 0.787f * a, 0.715f - 0.715f * a, 0.072f - 0.072f * a,
                       0.213f - 0.213f * a, 0.715f + 0.285f * a, 0.072f - 0.072f * a,
                       0.213f - 0.213f * a, 0.715f - 0.715f * a, 0.072f + 0.928f * a];
                break;
            case "hue":
                var r = a * Math.PI / 180;
                float c = (float)Math.Cos(r), s = (float)Math.Sin(r);
                rgb = [0.213f + c * 0.787f - s * 0.213f, 0.715f - c * 0.715f - s * 0.715f, 0.072f - c * 0.072f + s * 0.928f,
                       0.213f - c * 0.213f + s * 0.143f, 0.715f + c * 0.285f + s * 0.140f, 0.072f - c * 0.072f - s * 0.283f,
                       0.213f - c * 0.213f - s * 0.787f, 0.715f - c * 0.715f + s * 0.715f, 0.072f + c * 0.928f + s * 0.072f];
                break;
            case "sepia":
                var k = 1 - a;
                rgb = [0.393f + 0.607f * k, 0.769f - 0.769f * k, 0.189f - 0.189f * k,
                       0.349f - 0.349f * k, 0.686f + 0.314f * k, 0.168f - 0.168f * k,
                       0.272f - 0.272f * k, 0.534f - 0.534f * k, 0.131f + 0.869f * k];
                break;
            case "invert":
                rgb = [-1, 0, 0, 0, -1, 0, 0, 0, -1];
                offset = 1;
                break;
            default:
                float[] t = [TintColour.R / 255f, TintColour.G / 255f, TintColour.B / 255f];
                float[] l = [0.2126f, 0.7152f, 0.0722f];
                rgb = new float[9];
                for (var row = 0; row < 3; row++)
                {
                    for (var column = 0; column < 3; column++)
                        rgb[row * 3 + column] = a * t[row] * l[column] + (row == column ? 1 - a : 0);
                }

                break;
        }

        return [rgb[0], rgb[1], rgb[2], 0, offset, rgb[3], rgb[4], rgb[5], 0, offset, rgb[6], rgb[7], rgb[8], 0, offset, 0, 0, 0, 1, 0];
    }

    private static (string Name, float Amount) Parse(string operation)
    {
        var parts = operation.Split(' ');
        return (parts[0], parts.Length > 1 ? float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) : 0f);
    }

    // The photographs are opaque, so Skia's premultiplied surface holds the same values as straight colour.
    private static byte[] Skia(byte[] rgba, int width, int height, float[] matrix)
    {
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var source = new SKBitmap(info);
        Marshal.Copy(rgba, 0, source.GetPixels(), rgba.Length);
        using var target = new SKBitmap(info);
        using var image = SKImage.FromBitmap(source);
        using (var canvas = new SKCanvas(target))
        using (var paint = new SKPaint { ColorFilter = SKColorFilter.CreateColorMatrix(matrix), BlendMode = SKBlendMode.Src })
            canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest), paint);
        var result = new byte[rgba.Length];
        Marshal.Copy(target.GetPixels(), result, 0, result.Length);
        return result;
    }
}
