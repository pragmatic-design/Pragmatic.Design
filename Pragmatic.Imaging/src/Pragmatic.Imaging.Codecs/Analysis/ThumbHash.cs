using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Analysis;

/// <summary>
///     ThumbHash (evanw/thumbhash): an image of at most 100 × 100 as about 25 bytes, its colour as luminance and two
///     chroma channels, and alpha, each a few cosine components, that decodes to a placeholder of the image's aspect ratio
///     and keeps its transparency. The arithmetic is the JavaScript reference's, in its order and with its rounding (halves
///     up), so the bytes are the ones it writes and the pixels the ones it decodes.
/// </summary>
public static class ThumbHash
{
    /// <summary>The largest side the encoder takes; a larger image is to be reduced first, as the reference requires.</summary>
    public const int MaxSide = 100;

    /// <summary>The ThumbHash of <paramref name="image" />, whose colour is read straight, not premultiplied.</summary>
    /// <exception cref="ArgumentException">Thrown when a side is over <see cref="MaxSide" />.</exception>
    public static byte[] Encode(PixelBuffer image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Width > MaxSide || image.Height > MaxSide)
            throw new ArgumentException($"{image.Width}x{image.Height} does not fit in {MaxSide}x{MaxSide}; reduce it first.", nameof(image));

        using var lease = new Rgba8Lease(image);
        var rgba = lease.Image.Pixels;
        int w = image.Width, h = image.Height, n = w * h;

        double avgR = 0, avgG = 0, avgB = 0, avgA = 0;
        for (int i = 0, j = 0; i < n; i++, j += 4)
        {
            var alpha = rgba[j + 3] / 255.0;
            avgR += alpha / 255 * rgba[j];
            avgG += alpha / 255 * rgba[j + 1];
            avgB += alpha / 255 * rgba[j + 2];
            avgA += alpha;
        }

        if (avgA != 0)
        {
            avgR /= avgA;
            avgG /= avgA;
            avgB /= avgA;
        }

        var hasAlpha = avgA < n;
        var lLimit = hasAlpha ? 5 : 7;
        var lx = Math.Max(1, (int)Round(lLimit * w / (double)Math.Max(w, h)));
        var ly = Math.Max(1, (int)Round(lLimit * h / (double)Math.Max(w, h)));
        var l = ArrayPool<double>.Shared.Rent(n);
        var p = ArrayPool<double>.Shared.Rent(n);
        var q = ArrayPool<double>.Shared.Rent(n);
        var a = ArrayPool<double>.Shared.Rent(n);
        try
        {
            return Encode(rgba, w, h, avgR, avgG, avgB, hasAlpha, lx, ly, l, p, q, a);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(l);
            ArrayPool<double>.Shared.Return(p);
            ArrayPool<double>.Shared.Return(q);
            ArrayPool<double>.Shared.Return(a);
        }
    }

    private static byte[] Encode(ReadOnlySpan<byte> rgba, int w, int h, double avgR, double avgG, double avgB, bool hasAlpha, int lx, int ly,
        double[] l, double[] p, double[] q, double[] a)
    {
        var n = w * h;

        // Composited atop the average colour, as the reference does.
        for (int i = 0, j = 0; i < n; i++, j += 4)
        {
            var alpha = rgba[j + 3] / 255.0;
            var r = avgR * (1 - alpha) + alpha / 255 * rgba[j];
            var g = avgG * (1 - alpha) + alpha / 255 * rgba[j + 1];
            var b = avgB * (1 - alpha) + alpha / 255 * rgba[j + 2];
            l[i] = (r + g + b) / 3;
            p[i] = (r + g) / 2 - b;
            q[i] = r - g;
            a[i] = alpha;
        }

        var (lDc, lAc, lScale) = EncodeChannel(l, w, h, Math.Max(3, lx), Math.Max(3, ly));
        var (pDc, pAc, pScale) = EncodeChannel(p, w, h, 3, 3);
        var (qDc, qAc, qScale) = EncodeChannel(q, w, h, 3, 3);
        var (aDc, aAc, aScale) = hasAlpha ? EncodeChannel(a, w, h, 5, 5) : (0.0, new List<double>(), 0.0);

        var isLandscape = w > h;
        var header24 = (int)Round(63 * lDc) | ((int)Round(31.5 + 31.5 * pDc) << 6) | ((int)Round(31.5 + 31.5 * qDc) << 12)
                       | ((int)Round(31 * lScale) << 18) | ((hasAlpha ? 1 : 0) << 23);
        var header16 = (isLandscape ? ly : lx) | ((int)Round(63 * pScale) << 3) | ((int)Round(63 * qScale) << 9) | ((isLandscape ? 1 : 0) << 15);
        var acStart = hasAlpha ? 6 : 5;
        var acCount = lAc.Count + pAc.Count + qAc.Count + aAc.Count;
        var hash = new byte[acStart + (acCount + 1) / 2];
        hash[0] = (byte)(header24 & 255);
        hash[1] = (byte)((header24 >> 8) & 255);
        hash[2] = (byte)(header24 >> 16);
        hash[3] = (byte)(header16 & 255);
        hash[4] = (byte)(header16 >> 8);
        if (hasAlpha)
            hash[5] = (byte)((int)Round(15 * aDc) | ((int)Round(15 * aScale) << 4));

        var index = 0;
        foreach (var ac in hasAlpha ? new[] { lAc, pAc, qAc, aAc } : new[] { lAc, pAc, qAc })
        {
            foreach (var f in ac)
            {
                hash[acStart + (index >> 1)] |= (byte)((int)Round(15 * f) << ((index & 1) << 2));
                index++;
            }
        }

        return hash;
    }

    /// <summary>The placeholder a ThumbHash decodes to: at most 32 pixels a side, in its aspect ratio, straight alpha.</summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="hash" /> is too short to be a ThumbHash.</exception>
    public static PixelBuffer Decode(ReadOnlySpan<byte> hash)
    {
        RequireHeader(hash);
        var header24 = hash[0] | (hash[1] << 8) | (hash[2] << 16);
        var header16 = hash[3] | (hash[4] << 8);
        var lDc = (header24 & 63) / 63.0;
        var pDc = ((header24 >> 6) & 63) / 31.5 - 1;
        var qDc = ((header24 >> 12) & 63) / 31.5 - 1;
        var lScale = ((header24 >> 18) & 31) / 31.0;
        var hasAlpha = (header24 >> 23) != 0;
        var pScale = ((header16 >> 3) & 63) / 63.0;
        var qScale = ((header16 >> 9) & 63) / 63.0;
        var isLandscape = (header16 >> 15) != 0;
        var lx = Math.Max(3, isLandscape ? hasAlpha ? 5 : 7 : header16 & 7);
        var ly = Math.Max(3, isLandscape ? header16 & 7 : hasAlpha ? 5 : 7);
        var aDc = hasAlpha ? (At(hash, 5) & 15) / 15.0 : 1;
        var aScale = (At(hash, 5) >> 4) / 15.0;

        // The varying factors, saturation boosted by 1.25 to make up for the quantization, as the reference does.
        var acStart = hasAlpha ? 6 : 5;
        var index = 0;
        var lAc = DecodeChannel(hash, acStart, ref index, lx, ly, lScale);
        var pAc = DecodeChannel(hash, acStart, ref index, 3, 3, pScale * 1.25);
        var qAc = DecodeChannel(hash, acStart, ref index, 3, 3, qScale * 1.25);
        var aAc = hasAlpha ? DecodeChannel(hash, acStart, ref index, 5, 5, aScale) : [];

        var ratio = ApproximateAspectRatio(hash);
        var w = (int)Round(ratio > 1 ? 32 : 32 * ratio);
        var h = (int)Round(ratio > 1 ? 32 / ratio : 32);
        var image = new PixelBuffer(w, h);
        var rgba = image.Pixels;
        Span<double> fx = stackalloc double[Math.Max(lx, hasAlpha ? 5 : 3)];
        Span<double> fy = stackalloc double[Math.Max(ly, hasAlpha ? 5 : 3)];
        for (int y = 0, i = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++, i += 4)
            {
                double l = lDc, p = pDc, q = qDc, a = aDc;
                for (var cx = 0; cx < fx.Length; cx++)
                    fx[cx] = Math.Cos(Math.PI / w * (x + 0.5) * cx);
                for (var cy = 0; cy < fy.Length; cy++)
                    fy[cy] = Math.Cos(Math.PI / h * (y + 0.5) * cy);

                for (int cy = 0, j = 0; cy < ly; cy++)
                {
                    var fy2 = fy[cy] * 2;
                    for (var cx = cy != 0 ? 0 : 1; cx * ly < lx * (ly - cy); cx++, j++)
                        l += lAc[j] * fx[cx] * fy2;
                }

                for (int cy = 0, j = 0; cy < 3; cy++)
                {
                    var fy2 = fy[cy] * 2;
                    for (var cx = cy != 0 ? 0 : 1; cx < 3 - cy; cx++, j++)
                    {
                        var f = fx[cx] * fy2;
                        p += pAc[j] * f;
                        q += qAc[j] * f;
                    }
                }

                if (hasAlpha)
                {
                    for (int cy = 0, j = 0; cy < 5; cy++)
                    {
                        var fy2 = fy[cy] * 2;
                        for (var cx = cy != 0 ? 0 : 1; cx < 5 - cy; cx++, j++)
                            a += aAc[j] * fx[cx] * fy2;
                    }
                }

                var b = l - 2.0 / 3 * p;
                var r = (3 * l - b + q) / 2;
                var g = r - q;
                rgba[i] = ToByte(r);
                rgba[i + 1] = ToByte(g);
                rgba[i + 2] = ToByte(b);
                rgba[i + 3] = ToByte(a);
            }
        }

        return image;
    }

    /// <summary>The average colour a ThumbHash holds, each channel 0 to 1, straight alpha.</summary>
    public static (double Red, double Green, double Blue, double Alpha) AverageColour(ReadOnlySpan<byte> hash)
    {
        RequireHeader(hash);
        var header = hash[0] | (hash[1] << 8) | (hash[2] << 16);
        var l = (header & 63) / 63.0;
        var p = ((header >> 6) & 63) / 31.5 - 1;
        var q = ((header >> 12) & 63) / 31.5 - 1;
        var hasAlpha = (header >> 23) != 0;
        var a = hasAlpha ? (At(hash, 5) & 15) / 15.0 : 1;
        var b = l - 2.0 / 3 * p;
        var r = (3 * l - b + q) / 2;
        var g = r - q;
        return (Math.Max(0, Math.Min(1, r)), Math.Max(0, Math.Min(1, g)), Math.Max(0, Math.Min(1, b)), a);
    }

    /// <summary>The width over the height of the image a ThumbHash was made from, approximately.</summary>
    public static double ApproximateAspectRatio(ReadOnlySpan<byte> hash)
    {
        RequireHeader(hash);
        var header = hash[3];
        var hasAlpha = (hash[2] & 0x80) != 0;
        var isLandscape = (hash[4] & 0x80) != 0;
        var lx = isLandscape ? hasAlpha ? 5 : 7 : header & 7;
        var ly = isLandscape ? header & 7 : hasAlpha ? 5 : 7;
        return (double)lx / ly;
    }

    private static (double Dc, List<double> Ac, double Scale) EncodeChannel(double[] channel, int w, int h, int nx, int ny)
    {
        double dc = 0, scale = 0;
        var ac = new List<double>();
        var fx = new double[w];
        for (var cy = 0; cy < ny; cy++)
        {
            for (var cx = 0; cx * ny < nx * (ny - cy); cx++)
            {
                var f = 0.0;
                for (var x = 0; x < w; x++)
                    fx[x] = Math.Cos(Math.PI / w * cx * (x + 0.5));
                for (var y = 0; y < h; y++)
                {
                    var fy = Math.Cos(Math.PI / h * cy * (y + 0.5));
                    for (var x = 0; x < w; x++)
                        f += channel[x + y * w] * fx[x] * fy;
                }

                f /= w * h;
                if (cx != 0 || cy != 0)
                {
                    ac.Add(f);
                    scale = Math.Max(scale, Math.Abs(f));
                }
                else
                {
                    dc = f;
                }
            }
        }

        if (scale != 0)
        {
            for (var i = 0; i < ac.Count; i++)
                ac[i] = 0.5 + 0.5 / scale * ac[i];
        }

        return (dc, ac, scale);
    }

    private static double[] DecodeChannel(ReadOnlySpan<byte> hash, int acStart, ref int index, int nx, int ny, double scale)
    {
        var ac = new List<double>();
        for (var cy = 0; cy < ny; cy++)
        {
            for (var cx = cy != 0 ? 0 : 1; cx * ny < nx * (ny - cy); cx++)
            {
                ac.Add((((At(hash, acStart + (index >> 1)) >> ((index & 1) << 2)) & 15) / 7.5 - 1) * scale);
                index++;
            }
        }

        return [.. ac];
    }

    // JavaScript's Math.round rounds halves toward positive infinity; every value rounded here is at least zero, where that is
    // away from zero. .NET's default, to even, would differ only on an exact half with an even integer part.
    private static double Round(double value) => Math.Round(value, MidpointRounding.AwayFromZero);

    // A Uint8Array store of a value already clamped to 0..255: truncated.
    private static byte ToByte(double value) => (byte)Math.Max(0, 255 * Math.Min(1, value));

    // A byte past the end reads as zero, as an index past a typed array's end reads undefined, which | and & take as 0.
    private static int At(ReadOnlySpan<byte> hash, int index) => index < hash.Length ? hash[index] : 0;

    private static void RequireHeader(ReadOnlySpan<byte> hash)
    {
        if (hash.Length < 5)
            throw new ArgumentException("A ThumbHash has at least 5 bytes.", nameof(hash));
    }
}
