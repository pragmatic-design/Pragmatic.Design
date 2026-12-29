using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     An image's raw samples (ISO 32000-1 §8.9.3) unpacked to 8-bit RGBA: 1, 2, 4, 8 or 16 bits a component, each row
///     padded to a whole byte, each component mapped through the <c>/Decode</c> array into its colour space's range and
///     converted. A row the data stops short of is left transparent.
/// </summary>
internal static class ImageSamples
{
    /// <summary>The samples as colours, or null when the depth is not one of the five.</summary>
    public static PixelBuffer? ToRgba(PdfDocumentReader reader, PdfStream image, ReadOnlySpan<byte> data, RenderColourSpace space, int width, int height)
    {
        var bits = image.IntegerOf("BitsPerComponent", 8);
        var components = space.Components;
        if (bits is not (1 or 2 or 4 or 8 or 16) || components == 0)
            return null;

        var maximum = (1 << bits) - 1;
        var decode = Decode(reader, image, space, components, maximum);
        var key = ColourKey(reader, image, components);
        var stride = (width * components * bits + 7) / 8;
        var buffer = new PixelBuffer(width, height);
        buffer.Pixels.Clear();
        // An ICC-based image is unpacked as its device values and converted whole, through the profile's tables.
        var profile = space.Profile;
        var inks = profile is not null && space.Kind == RenderColourSpaceKind.Cmyk;
        var alpha = inks ? new byte[width * height] : null;
        Span<float> colour = stackalloc float[components];
        Span<int> raw = stackalloc int[components];
        for (var y = 0; y < height; y++)
        {
            if ((long)(y + 1) * stride > data.Length)
                break;
            var row = data.Slice(y * stride, stride);
            var pixels = buffer.Row(y);
            if (bits == 8 && key is null && DefaultDecode(decode, space, maximum) && space.Kind is RenderColourSpaceKind.Gray or RenderColourSpaceKind.Rgb)
            {
                CopyEightBit(row, pixels, components, width);
                continue;
            }

            var bit = 0;
            for (var x = 0; x < width; x++)
            {
                for (var c = 0; c < components; c++)
                {
                    raw[c] = Read(row, bit, bits);
                    bit += bits;
                    colour[c] = decode[2 * c] + raw[c] * (decode[2 * c + 1] - decode[2 * c]) / maximum;
                }

                var o = x * 4;
                var opacity = key is not null && Keyed(raw, key) ? (byte)0 : (byte)255;
                if (profile is not null)
                {
                    for (var c = 0; c < 4; c++)
                        pixels[o + c] = Unit(colour[Math.Min(c, components - 1)]);
                    if (inks)
                        alpha![y * width + x] = opacity;
                    else
                        pixels[o + 3] = opacity;
                    continue;
                }

                var rgba = space.ToRgba(colour);
                (pixels[o], pixels[o + 1], pixels[o + 2]) = (rgba.R, rgba.G, rgba.B);
                pixels[o + 3] = opacity;
            }
        }

        profile?.ConvertImage(buffer, alpha);
        return buffer;
    }

    private static byte Unit(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);

    /// <summary>
    ///     A one-component mask's samples as coverage, 0 to 255 a sample, at the mask's own size: a soft mask's grey, or for a
    ///     stencil (<paramref name="stencil" />) 255 where the sample, through its decode, is 0, the painted value.
    /// </summary>
    public static byte[]? Coverage(PdfDocumentReader reader, PdfStream mask, ReadOnlySpan<byte> data, int width, int height, bool stencil)
    {
        var bits = stencil ? 1 : mask.IntegerOf("BitsPerComponent", 8);
        if (bits is not (1 or 2 or 4 or 8 or 16))
            return null;
        var maximum = (1 << bits) - 1;
        var (low, high) = (0f, 1f);
        if (reader.Get<PdfArray>(mask, "Decode") is { Count: >= 2 } d && reader.Resolve(d[0]) is PdfNumber d0 && reader.Resolve(d[1]) is PdfNumber d1)
            (low, high) = ((float)d0.Value, (float)d1.Value);

        var stride = (width * bits + 7) / 8;
        var coverage = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            if ((long)(y + 1) * stride > data.Length)
                break;
            var row = data.Slice(y * stride, stride);
            for (var x = 0; x < width; x++)
            {
                var value = low + Read(row, x * bits, bits) * (high - low) / maximum;
                coverage[y * width + x] = stencil
                    ? value < 0.5f ? (byte)255 : (byte)0
                    : (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);
            }
        }

        return coverage;
    }

    // The /Decode array, two numbers a component; the default maps each component onto its space's range (§8.9.5.2).
    private static float[] Decode(PdfDocumentReader reader, PdfStream image, RenderColourSpace space, int components, int maximum)
    {
        var decode = new float[2 * components];
        for (var c = 0; c < components; c++)
            (decode[2 * c], decode[2 * c + 1]) = space.DefaultDecode(c, maximum);

        if (reader.Get<PdfArray>(image, "Decode") is { } array && array.Count >= 2 * components)
        {
            for (var i = 0; i < decode.Length; i++)
            {
                if (reader.Resolve(array[i]) is PdfNumber number && double.IsFinite(number.Value))
                    decode[i] = (float)number.Value;
            }
        }

        return decode;
    }

    private static bool DefaultDecode(float[] decode, RenderColourSpace space, int maximum)
    {
        for (var c = 0; c < decode.Length / 2; c++)
        {
            var (low, high) = space.DefaultDecode(c, maximum);
            if (decode[2 * c] != low || decode[2 * c + 1] != high)
                return false;
        }

        return true;
    }

    // A colour key mask (§8.9.6.4): a range of raw sample values for each component; a sample within every range is masked.
    private static int[]? ColourKey(PdfDocumentReader reader, PdfStream image, int components)
    {
        if (reader.Get<PdfArray>(image, "Mask") is not { } array || array.Count < 2 * components)
            return null;
        var key = new int[2 * components];
        for (var i = 0; i < key.Length; i++)
            key[i] = reader.Resolve(array[i]) is PdfNumber number ? (int)number.Value : 0;
        return key;
    }

    private static bool Keyed(ReadOnlySpan<int> raw, int[] key)
    {
        for (var c = 0; c < raw.Length; c++)
        {
            if (raw[c] < key[2 * c] || raw[c] > key[2 * c + 1])
                return false;
        }

        return true;
    }

    private static void CopyEightBit(ReadOnlySpan<byte> row, Span<byte> pixels, int components, int width)
    {
        for (var x = 0; x < width; x++)
        {
            var o = x * 4;
            if (components == 1)
            {
                pixels[o] = pixels[o + 1] = pixels[o + 2] = row[x];
            }
            else
            {
                pixels[o] = row[x * 3];
                pixels[o + 1] = row[x * 3 + 1];
                pixels[o + 2] = row[x * 3 + 2];
            }

            pixels[o + 3] = 255;
        }
    }

    // The value of `bits` bits from bit `at` of the row, most significant first; 16-bit samples are big-endian.
    private static int Read(ReadOnlySpan<byte> row, int at, int bits)
    {
        switch (bits)
        {
            case 8:
                return row[at >> 3];
            case 16:
                return (row[at >> 3] << 8) | row[(at >> 3) + 1];
            default:
                var shift = 8 - bits - (at & 7);
                return (row[at >> 3] >> shift) & ((1 << bits) - 1);
        }
    }
}
