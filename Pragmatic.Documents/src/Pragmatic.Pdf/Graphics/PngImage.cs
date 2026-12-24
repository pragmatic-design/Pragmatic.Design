using System.Buffers.Binary;
using System.IO.Compression;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Graphics;

/// <summary>
///     A PNG as a PDF image: the IDAT stream goes into the file as it is when the PDF can decode it
///     (grey, RGB and palette, no alpha), with Flate and the PNG predictors; with an alpha channel or a
///     transparent palette entry the pixels are decoded once, to split the colour from the soft mask.
/// </summary>
internal sealed class PngImage : PdfImage
{
    private PngImage(int width, int height)
        : base(width, height)
    {
    }

    public static PngImage Parse(ReadOnlySpan<byte> png)
    {
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (png.Length < 33 || !png[..8].SequenceEqual(signature))
            throw new PdfImageException("The image is not a PNG.");

        var width = (int)BinaryPrimitives.ReadUInt32BigEndian(png[16..]);
        var height = (int)BinaryPrimitives.ReadUInt32BigEndian(png[20..]);
        var depth = png[24];
        var colorType = png[25];
        var interlace = png[28];
        if (width <= 0 || height <= 0)
            throw new PdfImageException("The PNG declares an empty image.");
        if (interlace != 0)
            throw new PdfImageException("Interlaced (Adam7) PNGs are not supported yet.");

        var idat = new MemoryStream();
        ReadOnlySpan<byte> palette = default;
        ReadOnlySpan<byte> transparency = default;
        var offset = 8;
        while (offset + 12 <= png.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png[offset..]);
            var type = png.Slice(offset + 4, 4);
            if (length < 0 || offset + 12 + length > png.Length)
                throw new PdfImageException("A PNG chunk runs past the end of the data.");
            var data = png.Slice(offset + 8, length);
            if (type.SequenceEqual("IDAT"u8))
                idat.Write(data);
            else if (type.SequenceEqual("PLTE"u8))
                palette = data;
            else if (type.SequenceEqual("tRNS"u8))
                transparency = data;
            else if (type.SequenceEqual("IEND"u8))
                break;
            offset += 12 + length;
        }

        var image = new PngImage(width, height) { BitsPerComponent = depth };
        var channels = colorType switch
        {
            0 => 1, // grey
            2 => 3, // RGB
            3 => 1, // palette indices
            4 => 2, // grey + alpha
            6 => 4, // RGB + alpha
            _ => throw new PdfImageException($"PNG colour type {colorType} is not valid."),
        };

        var paletteTransparent = colorType == 3 && !transparency.IsEmpty;
        if (colorType is 4 or 6 || paletteTransparent)
        {
            image.DecodeWithAlpha(idat.ToArray(), colorType, depth, channels, palette, transparency);
            return image;
        }

        // Passthrough: the PDF inflates and un-predicts the rows itself.
        image.ColorSpace = colorType switch
        {
            0 => new PdfName("DeviceGray"),
            2 => new PdfName("DeviceRGB"),
            _ => IndexedColorSpace(palette),
        };
        image.Data = idat.ToArray();
        image.Filter = "FlateDecode";
        image.DecodeParms = new PdfDictionary()
            .Set("Predictor", 15)
            .Set("Colors", channels)
            .Set("BitsPerComponent", depth)
            .Set("Columns", width);
        if (!transparency.IsEmpty && colorType is 0 or 2)
            image.ColorKeyMask = ColorKey(transparency, colorType);
        return image;
    }

    private static PdfObject IndexedColorSpace(ReadOnlySpan<byte> palette)
    {
        if (palette.IsEmpty || palette.Length % 3 != 0)
            throw new PdfImageException("The palette PNG has no valid PLTE chunk.");
        return new PdfArray(new PdfName("Indexed"), new PdfName("DeviceRGB"), PdfNumber.Of(palette.Length / 3 - 1), new PdfString(palette.ToArray()));
    }

    /// <summary>A grey or RGB tRNS chunk: the one sample value that is transparent, as a colour-key mask range.</summary>
    private static PdfArray ColorKey(ReadOnlySpan<byte> transparency, int colorType)
    {
        var mask = new PdfArray();
        var count = colorType == 0 ? 1 : 3;
        for (var i = 0; i < count && i * 2 + 1 < transparency.Length; i++)
        {
            int value = BinaryPrimitives.ReadUInt16BigEndian(transparency[(i * 2)..]);
            mask.Add(value).Add(value);
        }

        return mask;
    }

    /// <summary>Inflates and un-filters the rows, then splits colour and alpha into two 8-bit images.</summary>
    private void DecodeWithAlpha(byte[] idat, int colorType, int depth, int channels, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> transparency)
    {
        if (depth is not (8 or 16) && colorType != 3)
            throw new PdfImageException($"PNG bit depth {depth} with alpha is not supported.");

        var bytesPerSample = depth == 16 ? 2 : 1;
        var bitsPerPixel = channels * depth;
        var stride = (Width * bitsPerPixel + 7) / 8;
        var raw = new byte[(stride + 1) * Height];
        using (var zlib = new ZLibStream(new MemoryStream(idat), CompressionMode.Decompress))
        {
            var read = 0;
            while (read < raw.Length)
            {
                var n = zlib.Read(raw, read, raw.Length - read);
                if (n == 0)
                    throw new PdfImageException("The PNG image data ends before the last row.");
                read += n;
            }
        }

        Unfilter(raw, stride, Height, Math.Max(1, bitsPerPixel / 8));

        var colorChannels = colorType switch { 4 => 1, 6 => 3, _ => 3 };
        var color = new byte[Width * Height * colorChannels];
        var alpha = new byte[Width * Height];
        for (var y = 0; y < Height; y++)
        {
            var row = raw.AsSpan(y * (stride + 1) + 1, stride);
            for (var x = 0; x < Width; x++)
            {
                var pixel = (y * Width + x);
                if (colorType == 3)
                {
                    var index = ReadIndex(row, x, depth);
                    for (var c = 0; c < 3; c++)
                        color[pixel * 3 + c] = index * 3 + c < palette.Length ? palette[index * 3 + c] : (byte)0;
                    alpha[pixel] = index < transparency.Length ? transparency[index] : (byte)255;
                }
                else
                {
                    var source = x * channels * bytesPerSample;
                    for (var c = 0; c < colorChannels; c++)
                        color[pixel * colorChannels + c] = row[source + c * bytesPerSample]; // the high byte of a 16-bit sample
                    alpha[pixel] = row[source + colorChannels * bytesPerSample];
                }
            }
        }

        BitsPerComponent = 8;
        ColorSpace = new PdfName(colorChannels == 1 ? "DeviceGray" : "DeviceRGB");
        Data = color;
        SoftMask = alpha;
    }

    private static int ReadIndex(ReadOnlySpan<byte> row, int x, int depth) => depth switch
    {
        8 => row[x],
        4 => (row[x / 2] >> (4 - 4 * (x % 2))) & 0xF,
        2 => (row[x / 4] >> (6 - 2 * (x % 4))) & 0x3,
        1 => (row[x / 8] >> (7 - (x % 8))) & 0x1,
        _ => throw new PdfImageException($"PNG palette bit depth {depth} is not valid."),
    };

    /// <summary>Undoes the per-row filters (None, Sub, Up, Average, Paeth) in place; each row keeps its filter byte in front.</summary>
    private static void Unfilter(byte[] raw, int stride, int height, int bytesPerPixel)
    {
        for (var y = 0; y < height; y++)
        {
            var rowStart = y * (stride + 1);
            var filter = raw[rowStart];
            var row = raw.AsSpan(rowStart + 1, stride);
            var previous = y > 0 ? raw.AsSpan(rowStart - stride, stride) : Span<byte>.Empty;
            for (var i = 0; i < stride; i++)
            {
                int a = i >= bytesPerPixel ? row[i - bytesPerPixel] : 0;
                int b = y > 0 ? previous[i] : 0;
                int c = y > 0 && i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;
                var predictor = filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => throw new PdfImageException($"PNG filter type {filter} is not valid."),
                };
                row[i] = (byte)(row[i] + predictor);
            }
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
