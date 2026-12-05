using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Features.Tests;

/// <summary>
///     The images every cell starts from, built from arithmetic so no library made them: each test writes one with a
///     library other than the one under test, or hands it over as raw pixels, and compares what comes back with it.
/// </summary>
public static class Sources
{
    public const int Width = 64;
    public const int Height = 48;

    /// <summary>Opaque, smooth gradients with a few hard edges: what a lossy codec and a resampler both handle.</summary>
    public static RgbaImage Photo { get; } = Build((x, y) =>
    {
        var edge = (x / 16 + y / 12) % 2 == 0 ? 40 : 0;
        return ((byte)(x * 3 + edge), (byte)(y * 4 + 20), (byte)(120 + (x - y) + edge), (byte)255);
    });

    /// <summary><see cref="Photo" /> with alpha rising from 64 on the left to 253 on the right.</summary>
    public static RgbaImage Translucent { get; } = Build((x, y) =>
    {
        var p = Photo.Pixels.AsSpan((y * Width + x) * 4, 4);
        return (p[0], p[1], p[2], (byte)(64 + x * 3));
    });

    /// <summary>Opaque, every channel a multiple of 51: at most 216 colours, which a palette holds exactly.</summary>
    public static RgbaImage Paletted { get; } = Build((x, y) =>
        ((byte)(x / 11 * 51), (byte)(y / 8 * 51), (byte)((x + y) / 19 * 51), (byte)255));

    /// <summary>Opaque grey: red, green and blue equal.</summary>
    public static RgbaImage Grey { get; } = Build((x, y) =>
    {
        var v = (byte)(x * 3 + y * 1);
        return (v, v, v, (byte)255);
    });

    private static RgbaImage Build(Func<int, int, (byte R, byte G, byte B, byte A)> pixel)
    {
        var pixels = new byte[Width * Height * 4];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var (r, g, b, a) = pixel(x, y);
                var o = (y * Width + x) * 4;
                pixels[o] = r;
                pixels[o + 1] = g;
                pixels[o + 2] = b;
                pixels[o + 3] = a;
            }
        }

        return new RgbaImage(Width, Height, pixels);
    }
}
