using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Features.Tests;

/// <summary>
///     What an operation should give, computed here from the definition, with no library: exact for the moves that do
///     not resample, a plain reference for the ones that do (a 2 x 2 average, a Gaussian, ITU-R BT.601 luma), which a
///     library's own filter matches within <see cref="Expect.LossySsim" />.
/// </summary>
public static class Expected
{
    public static RgbaImage Crop(RgbaImage source, int x, int y, int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var row = 0; row < height; row++)
            Array.Copy(source.Pixels, ((y + row) * source.Width + x) * 4, pixels, row * width * 4, width * 4);
        return new RgbaImage(width, height, pixels);
    }

    /// <summary>A quarter turn clockwise: the bottom-left pixel becomes the top-left one.</summary>
    public static RgbaImage RotateClockwise(RgbaImage source) =>
        Map(source.Height, source.Width, source, (x, y) => (y, source.Height - 1 - x));

    public static RgbaImage FlipHorizontal(RgbaImage source) =>
        Map(source.Width, source.Height, source, (x, y) => (source.Width - 1 - x, y));

    /// <summary>Half the size, each pixel the mean of the 2 x 2 block it covers.</summary>
    public static RgbaImage HalfSize(RgbaImage source)
    {
        int width = source.Width / 2, height = source.Height / 2;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                for (var c = 0; c < 4; c++)
                {
                    var sum = At(source, 2 * x, 2 * y, c) + At(source, 2 * x + 1, 2 * y, c) + At(source, 2 * x, 2 * y + 1, c) + At(source, 2 * x + 1, 2 * y + 1, c);
                    pixels[(y * width + x) * 4 + c] = (byte)((sum + 2) / 4);
                }
            }
        }

        return new RgbaImage(width, height, pixels);
    }

    /// <summary>ITU-R BT.601 luma of the gamma-encoded values, in red, green and blue.</summary>
    public static RgbaImage Greyscale(RgbaImage source)
    {
        var pixels = (byte[])source.Pixels.Clone();
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var luma = (byte)Math.Round(0.299 * pixels[i] + 0.587 * pixels[i + 1] + 0.114 * pixels[i + 2]);
            pixels[i] = pixels[i + 1] = pixels[i + 2] = luma;
        }

        return new RgbaImage(source.Width, source.Height, pixels);
    }

    /// <summary>A Gaussian of that sigma, three sigmas each side, the border repeated.</summary>
    public static RgbaImage GaussianBlur(RgbaImage source, double sigma)
    {
        var radius = (int)Math.Ceiling(3 * sigma);
        var weights = new double[2 * radius + 1];
        for (var i = -radius; i <= radius; i++)
            weights[i + radius] = Math.Exp(-(i * i) / (2 * sigma * sigma));
        var total = weights.Sum();
        for (var i = 0; i < weights.Length; i++)
            weights[i] /= total;

        var horizontal = Convolve(source, weights, radius, horizontalPass: true);
        return Convolve(horizontal, weights, radius, horizontalPass: false);
    }

    /// <summary>Red, green and blue equal within one step everywhere.</summary>
    public static bool IsGrey(RgbaImage image)
    {
        var p = image.Pixels;
        for (var i = 0; i < p.Length; i += 4)
        {
            if (Math.Abs(p[i] - p[i + 1]) > 1 || Math.Abs(p[i] - p[i + 2]) > 1)
                return false;
        }

        return true;
    }

    private static RgbaImage Convolve(RgbaImage source, double[] weights, int radius, bool horizontalPass)
    {
        var pixels = new byte[source.Pixels.Length];
        for (var y = 0; y < source.Height; y++)
        {
            for (var x = 0; x < source.Width; x++)
            {
                for (var c = 0; c < 4; c++)
                {
                    var sum = 0.0;
                    for (var k = -radius; k <= radius; k++)
                    {
                        var sx = horizontalPass ? Math.Clamp(x + k, 0, source.Width - 1) : x;
                        var sy = horizontalPass ? y : Math.Clamp(y + k, 0, source.Height - 1);
                        sum += weights[k + radius] * At(source, sx, sy, c);
                    }

                    pixels[(y * source.Width + x) * 4 + c] = (byte)Math.Clamp(Math.Round(sum), 0, 255);
                }
            }
        }

        return new RgbaImage(source.Width, source.Height, pixels);
    }

    private static RgbaImage Map(int width, int height, RgbaImage source, Func<int, int, (int X, int Y)> from)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (sx, sy) = from(x, y);
                Array.Copy(source.Pixels, (sy * source.Width + sx) * 4, pixels, (y * width + x) * 4, 4);
            }
        }

        return new RgbaImage(width, height, pixels);
    }

    private static int At(RgbaImage image, int x, int y, int channel) => image.Pixels[(y * image.Width + x) * 4 + channel];
}
