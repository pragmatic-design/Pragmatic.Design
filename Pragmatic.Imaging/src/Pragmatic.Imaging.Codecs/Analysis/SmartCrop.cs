using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Analysis;

/// <summary>
///     Where to cut a smaller image from a larger one so it keeps what matters, as libvips's <c>smartcrop</c> decides it (8.18):
///     by <see cref="SmartCropStrategy.Entropy" />, trimming the duller edge a slice at a time, or by
///     <see cref="SmartCropStrategy.Attention" />, centring on the point edges, skin tones and saturated colour draw the eye to.
///     An image with transparency is judged premultiplied, so what is hidden does not count.
/// </summary>
public static class SmartCrop
{
    private const int AttentionSide = 32;

    // smartcrop.js's skin colour, as a unit vector in XYZ, which libvips takes over.
    private static readonly (double X, double Y, double Z) Skin = (0.78, 0.57, 0.44);

    /// <summary>The top-left corner of the <paramref name="width" /> × <paramref name="height" /> crop to keep.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the crop is empty or larger than the image, or the strategy is not one of the values.</exception>
    public static (int Left, int Top) Find(PixelBuffer image, int width, int height, SmartCropStrategy strategy = SmartCropStrategy.Attention)
    {
        Validate(image, width, height);
        return strategy switch
        {
            SmartCropStrategy.Attention => Centred(image, width, height, AttentionCentre(image, width, height)),
            SmartCropStrategy.Entropy => ByEntropy(image, width, height),
            _ => throw new ArgumentOutOfRangeException(nameof(strategy), strategy, "Not a smart crop strategy."),
        };
    }

    /// <summary>
    ///     The point the attention strategy centres a <paramref name="width" /> × <paramref name="height" /> crop on, in the
    ///     image's pixels: the image's focal point, at the precision of a 32-pixel grid.
    /// </summary>
    public static (int X, int Y) AttentionCentre(PixelBuffer image, int width, int height)
    {
        Validate(image, width, height);
        var hscale = (double)AttentionSide / image.Width;
        var vscale = (double)AttentionSide / image.Height;
        var sigma = Math.Max(Math.Sqrt(Math.Pow(width * hscale, 2) + Math.Pow(height * vscale, 2)) / 10, 1.0);

        using var lease = new Rgba8Lease(image);
        using var small = Resampler.Resize(lease.Image, AttentionSide, AttentionSide);
        var score = Interest(small);
        var blurred = Blur(score, sigma);

        var best = 0;
        for (var i = 1; i < blurred.Length; i++)
        {
            if (blurred[i] > blurred[best])
                best = i;
        }

        return ((int)(best % AttentionSide / hscale), (int)(best / AttentionSide / vscale));
    }

    /// <summary>The largest crop of <paramref name="aspectRatio" /> (width over height) an image of the given size holds.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="aspectRatio" /> is not a positive, finite number.</exception>
    public static (int Width, int Height) LargestOfAspect(int imageWidth, int imageHeight, double aspectRatio)
    {
        if (!(aspectRatio > 0 && double.IsFinite(aspectRatio)))
            throw new ArgumentOutOfRangeException(nameof(aspectRatio), aspectRatio, "An aspect ratio is a positive, finite number.");
        var width = Math.Min(imageWidth, Math.Max(1, (int)Math.Round(imageHeight * aspectRatio)));
        var height = Math.Min(imageHeight, Math.Max(1, (int)Math.Round(width / aspectRatio)));
        return (width, height);
    }

    private static void Validate(PixelBuffer image, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, image.Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, image.Height);
    }

    private static (int Left, int Top) Centred(PixelBuffer image, int width, int height, (int X, int Y) centre) =>
        (Math.Clamp(centre.X - width / 2, 0, image.Width - width), Math.Clamp(centre.Y - height / 2, 0, image.Height - height));

    // libvips's loop: trim the smaller-entropy slice off each axis that still needs trimming, at most an eighth of the larger
    // excess at a time, the width first and then the height of what remains.
    private static (int Left, int Top) ByEntropy(PixelBuffer image, int targetWidth, int targetHeight)
    {
        using var lease = new Rgba8Lease(image);
        var pixels = lease.Image.Pixels;
        var stride = lease.Image.Width * 4;
        var bands = PixelRows.IsOpaque(lease.Image) ? 3 : 4;
        int left = 0, top = 0, width = image.Width, height = image.Height;
        var maxSlice = (int)Math.Max(Math.Ceiling((width - targetWidth) / 8.0), Math.Ceiling((height - targetHeight) / 8.0));
        Span<int> counts = stackalloc int[256 * 4];
        while (width > targetWidth || height > targetHeight)
        {
            var sliceWidth = Math.Min(width - targetWidth, maxSlice);
            var sliceHeight = Math.Min(height - targetHeight, maxSlice);
            if (sliceWidth > 0)
            {
                var leftScore = Entropy(pixels, stride, bands, left, top, sliceWidth, height, counts);
                var rightScore = Entropy(pixels, stride, bands, left + width - sliceWidth, top, sliceWidth, height, counts);
                width -= sliceWidth;
                if (leftScore < rightScore)
                    left += sliceWidth;
            }

            if (sliceHeight > 0)
            {
                var topScore = Entropy(pixels, stride, bands, left, top, width, sliceHeight, counts);
                var bottomScore = Entropy(pixels, stride, bands, left, top + height - sliceHeight, width, sliceHeight, counts);
                height -= sliceHeight;
                if (topScore < bottomScore)
                    top += sliceHeight;
            }
        }

        return (left, top);
    }

    // libvips's vips_hist_entropy over vips_hist_find: one histogram a band, pooled, -Σ p log2 p with p = count over pixels
    // times bands. Translucent pixels count premultiplied, as libvips premultiplies before it looks.
    private static double Entropy(ReadOnlySpan<byte> pixels, int stride, int bands, int left, int top, int width, int height, Span<int> counts)
    {
        counts.Clear();
        for (var y = top; y < top + height; y++)
        {
            var row = pixels.Slice(y * stride + left * 4, width * 4);
            for (var p = 0; p < row.Length; p += 4)
            {
                if (bands == 3)
                {
                    counts[row[p]]++;
                    counts[256 + row[p + 1]]++;
                    counts[512 + row[p + 2]]++;
                }
                else
                {
                    var a = row[p + 3];
                    counts[(row[p] * a + 127) / 255]++;
                    counts[256 + (row[p + 1] * a + 127) / 255]++;
                    counts[512 + (row[p + 2] * a + 127) / 255]++;
                    counts[768 + a]++;
                }
            }
        }

        var total = (double)width * height * bands;
        var entropy = 0.0;
        foreach (var count in counts[..(256 * bands)])
        {
            if (count == 0)
                continue;
            var share = count / total;
            entropy -= share * Math.Log2(share);
        }

        return entropy;
    }

    // libvips's interest map on the small copy: the Y edges (a 3 × 3 Laplacian, times five, absolute), the closeness to
    // skin, and Lab's a* (red over green), the last two only where Y is above 5 of 100.
    private static double[] Interest(PixelBuffer small)
    {
        var n = AttentionSide * AttentionSide;
        var x = new double[n];
        var y = new double[n];
        var z = new double[n];
        var rgba = small.Pixels;
        var opaque = PixelRows.IsOpaque(small);
        for (var i = 0; i < n; i++)
        {
            var alpha = opaque ? 1.0 : rgba[i * 4 + 3] / 255.0;
            var r = Linear(rgba[i * 4] * alpha);
            var g = Linear(rgba[i * 4 + 1] * alpha);
            var b = Linear(rgba[i * 4 + 2] * alpha);
            x[i] = 100 * (0.4124 * r + 0.3576 * g + 0.1805 * b);
            y[i] = 100 * (0.2126 * r + 0.7152 * g + 0.0722 * b);
            z[i] = 100 * (0.0193 * r + 0.1192 * g + 0.9505 * b);
        }

        var score = new double[n];
        for (var row = 0; row < AttentionSide; row++)
        {
            for (var column = 0; column < AttentionSide; column++)
            {
                var i = row * AttentionSide + column;
                var laplacian = 4 * y[i] - y[At(row - 1, column)] - y[At(row + 1, column)] - y[At(row, column - 1)] - y[At(row, column + 1)];
                score[i] = Math.Abs(5 * laplacian);
                if (y[i] <= 5)
                    continue;

                var magnitude = Math.Sqrt(x[i] * x[i] + y[i] * y[i] + z[i] * z[i]);
                double dx = x[i] / magnitude - Skin.X, dy = y[i] / magnitude - Skin.Y, dz = z[i] / magnitude - Skin.Z;
                score[i] += 100 - 100 * Math.Sqrt(dx * dx + dy * dy + dz * dz);
                score[i] += 500 * (LabF(x[i] / 95.047) - LabF(y[i] / 100.0));
            }
        }

        return score;
    }

    private static int At(int row, int column) =>
        Math.Clamp(row, 0, AttentionSide - 1) * AttentionSide + Math.Clamp(column, 0, AttentionSide - 1);

    // A separable Gaussian, edges repeated, the kernel cut where it falls under a fifth of its peak, as libvips's gaussmat.
    private static double[] Blur(double[] plane, double sigma)
    {
        var radius = (int)Math.Ceiling(sigma * Math.Sqrt(-2 * Math.Log(0.2)));
        var kernel = new double[2 * radius + 1];
        var sum = 0.0;
        for (var k = -radius; k <= radius; k++)
            sum += kernel[k + radius] = Math.Exp(-k * k / (2 * sigma * sigma));
        for (var k = 0; k < kernel.Length; k++)
            kernel[k] /= sum;

        var across = new double[plane.Length];
        var result = new double[plane.Length];
        for (var row = 0; row < AttentionSide; row++)
        {
            for (var column = 0; column < AttentionSide; column++)
            {
                var value = 0.0;
                for (var k = -radius; k <= radius; k++)
                    value += kernel[k + radius] * plane[At(row, column + k)];
                across[row * AttentionSide + column] = value;
            }
        }

        for (var row = 0; row < AttentionSide; row++)
        {
            for (var column = 0; column < AttentionSide; column++)
            {
                var value = 0.0;
                for (var k = -radius; k <= radius; k++)
                    value += kernel[k + radius] * across[At(row + k, column)];
                result[row * AttentionSide + column] = value;
            }
        }

        return result;
    }

    private static double Linear(double value)
    {
        var v = value / 255;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    private static double LabF(double t) => t > 0.008856 ? Math.Cbrt(t) : 7.787 * t + 16.0 / 116;
}
