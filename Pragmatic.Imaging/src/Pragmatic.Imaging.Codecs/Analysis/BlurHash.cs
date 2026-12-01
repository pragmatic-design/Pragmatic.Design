namespace Pragmatic.Imaging.Codecs.Analysis;

/// <summary>
///     BlurHash (woltapp/blurhash): an image as a short string of base-83 digits, the average colour and a few cosine
///     components of the linear colour, that decodes to a blurred placeholder. Alpha is ignored.
/// </summary>
/// <remarks>
///     The maximum AC value is the largest magnitude, as the specification's reference (the Swift encoder) and the C encoder
///     take it. The TypeScript encoder on npm takes the largest signed value instead, and writes another string wherever the
///     largest magnitude is a negative component (four of the seven published test images); its placeholder is the poorer one,
///     as the negative components then clip. The arithmetic is otherwise the reference's, in double precision and its order.
///     Every decoder reads either string.
/// </remarks>
public static class BlurHash
{
    private const string Digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz#$%*+,-.:;=?@[]^_{|}~";

    private static readonly double[] Linear = BuildLinear();

    /// <summary>The BlurHash of <paramref name="image" /> with <paramref name="componentsX" /> × <paramref name="componentsY" /> components, 1 to 9 each.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a component count is outside 1..9.</exception>
    public static string Encode(PixelBuffer image, int componentsX = 4, int componentsY = 3)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfLessThan(componentsX, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(componentsX, 9);
        ArgumentOutOfRangeException.ThrowIfLessThan(componentsY, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(componentsY, 9);

        using var lease = new Rgba8Lease(image);
        var rgba = lease.Image.Pixels;
        int width = lease.Image.Width, height = lease.Image.Height;
        var factors = new double[componentsX * componentsY * 3];
        var cosX = new double[width];
        var cosY = new double[height];
        for (var cy = 0; cy < componentsY; cy++)
        {
            for (var cx = 0; cx < componentsX; cx++)
            {
                var normalisation = cx == 0 && cy == 0 ? 1.0 : 2.0;
                for (var x = 0; x < width; x++)
                    cosX[x] = Math.Cos(Math.PI * cx * x / width);
                for (var y = 0; y < height; y++)
                    cosY[y] = Math.Cos(Math.PI * cy * y / height);

                // Column by column, as the reference sums: floating point is not associative.
                double r = 0, g = 0, b = 0;
                for (var x = 0; x < width; x++)
                {
                    for (var y = 0; y < height; y++)
                    {
                        var basis = normalisation * cosX[x] * cosY[y];
                        var p = (y * width + x) * 4;
                        r += basis * Linear[rgba[p]];
                        g += basis * Linear[rgba[p + 1]];
                        b += basis * Linear[rgba[p + 2]];
                    }
                }

                var scale = 1.0 / (width * height);
                var k = (cy * componentsX + cx) * 3;
                factors[k] = r * scale;
                factors[k + 1] = g * scale;
                factors[k + 2] = b * scale;
            }
        }

        Span<char> hash = stackalloc char[4 + 2 * componentsX * componentsY];
        Encode83(componentsX - 1 + (componentsY - 1) * 9, hash[..1]);
        double maximumValue;
        if (factors.Length > 3)
        {
            var actualMaximum = 0.0;
            for (var i = 3; i < factors.Length; i++)
                actualMaximum = Math.Max(actualMaximum, Math.Abs(factors[i]));
            var quantisedMaximum = (int)Math.Floor(Math.Max(0, Math.Min(82, Math.Floor(actualMaximum * 166 - 0.5))));
            maximumValue = (quantisedMaximum + 1) / 166.0;
            Encode83(quantisedMaximum, hash.Slice(1, 1));
        }
        else
        {
            maximumValue = 1;
            Encode83(0, hash.Slice(1, 1));
        }

        Encode83((ToSrgb(factors[0]) << 16) + (ToSrgb(factors[1]) << 8) + ToSrgb(factors[2]), hash.Slice(2, 4));
        for (var i = 1; i < componentsX * componentsY; i++)
        {
            var value = Quantise(factors[i * 3], maximumValue) * 19 * 19 + Quantise(factors[i * 3 + 1], maximumValue) * 19
                        + Quantise(factors[i * 3 + 2], maximumValue);
            Encode83(value, hash.Slice(4 + i * 2, 2));
        }

        return new string(hash);
    }

    /// <summary>
    ///     The <paramref name="width" /> × <paramref name="height" /> image a BlurHash describes, opaque. <paramref name="punch" />
    ///     scales the components' contrast; 1 is the image as encoded.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="hash" /> is not a BlurHash.</exception>
    public static PixelBuffer Decode(string hash, int width = 32, int height = 32, double punch = 1)
    {
        ArgumentNullException.ThrowIfNull(hash);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (!(punch > 0 && double.IsFinite(punch)))
            throw new ArgumentOutOfRangeException(nameof(punch), punch, "Punch is a positive, finite number.");
        if (hash.Length < 6)
            throw new ArgumentException("A BlurHash has at least 6 characters.", nameof(hash));

        var sizeFlag = Decode83(hash, 0, 1);
        var numY = sizeFlag / 9 + 1;
        var numX = sizeFlag % 9 + 1;
        if (hash.Length != 4 + 2 * numX * numY)
            throw new ArgumentException($"A BlurHash of {numX} × {numY} components has {4 + 2 * numX * numY} characters; this one has {hash.Length}.", nameof(hash));

        var maximumValue = (Decode83(hash, 1, 1) + 1) / 166.0 * punch;
        var colours = new double[numX * numY * 3];
        var dc = Decode83(hash, 2, 4);
        colours[0] = Linear[dc >> 16];
        colours[1] = Linear[(dc >> 8) & 255];
        colours[2] = Linear[dc & 255];
        for (var i = 1; i < numX * numY; i++)
        {
            var value = Decode83(hash, 4 + i * 2, 2);
            colours[i * 3] = SignedSquare((value / (19 * 19) - 9) / 9.0) * maximumValue;
            colours[i * 3 + 1] = SignedSquare((value / 19 % 19 - 9) / 9.0) * maximumValue;
            colours[i * 3 + 2] = SignedSquare((value % 19 - 9) / 9.0) * maximumValue;
        }

        var image = new PixelBuffer(width, height);
        var pixels = image.Pixels;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                double r = 0, g = 0, b = 0;
                for (var j = 0; j < numY; j++)
                {
                    for (var i = 0; i < numX; i++)
                    {
                        var basis = Math.Cos(Math.PI * x * i / width) * Math.Cos(Math.PI * y * j / height);
                        var c = (i + j * numX) * 3;
                        r += colours[c] * basis;
                        g += colours[c + 1] * basis;
                        b += colours[c + 2] * basis;
                    }
                }

                var p = (y * width + x) * 4;
                pixels[p] = (byte)ToSrgb(r);
                pixels[p + 1] = (byte)ToSrgb(g);
                pixels[p + 2] = (byte)ToSrgb(b);
                pixels[p + 3] = 255;
            }
        }

        return image;
    }

    private static int Quantise(double value, double maximumValue) =>
        (int)Math.Floor(Math.Max(0, Math.Min(18, Math.Floor(SignedPow(value / maximumValue, 0.5) * 9 + 9.5))));

    private static double SignedPow(double value, double exponent) => (value < 0 ? -1 : 1) * Math.Pow(Math.Abs(value), exponent);

    private static double SignedSquare(double value) => SignedPow(value, 2.0);

    private static int ToSrgb(double value)
    {
        var v = Math.Max(0, Math.Min(1, value));
        return v <= 0.0031308 ? (int)Math.Truncate(v * 12.92 * 255 + 0.5) : (int)Math.Truncate((1.055 * Math.Pow(v, 1 / 2.4) - 0.055) * 255 + 0.5);
    }

    private static double[] BuildLinear()
    {
        var table = new double[256];
        for (var i = 0; i < 256; i++)
        {
            var v = i / 255.0;
            table[i] = v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        return table;
    }

    private static void Encode83(int value, Span<char> destination)
    {
        for (var i = destination.Length - 1; i >= 0; i--)
        {
            destination[i] = Digits[value % 83];
            value /= 83;
        }
    }

    private static int Decode83(string hash, int start, int length)
    {
        var value = 0;
        for (var i = start; i < start + length; i++)
        {
            var digit = Digits.IndexOf(hash[i], StringComparison.Ordinal);
            if (digit < 0)
                throw new ArgumentException($"'{hash[i]}' is not a base-83 digit.", nameof(hash));
            value = value * 83 + digit;
        }

        return value;
    }
}
