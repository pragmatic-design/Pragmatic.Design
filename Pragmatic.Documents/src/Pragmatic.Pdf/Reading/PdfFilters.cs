using System.Buffers;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     The standard stream filters of ISO 32000-1 §7.4 that decode to bytes: Flate and LZW with the
///     PNG and TIFF predictors, ASCIIHex, ASCII85, RunLength, and CCITTFax and JBIG2 to one-bit samples. The
///     other image filters (DCT, JPX) are not decoded here: the data stops at the first of them and its name
///     is reported.
///     Damaged data decodes as far as it goes, as readers do, rather than failing the whole stream.
/// </summary>
internal static class PdfFilters
{
    /// <summary>
    ///     The data through <paramref name="filters" />. A <paramref name="budget" /> bounds what each filter may produce and
    ///     how long it may run: the filters that expand (Flate, LZW, RunLength) check as they write, so a bomb is stopped
    ///     before its output is allocated, not after.
    /// </summary>
    public static ReadOnlyMemory<byte> Decode(ReadOnlyMemory<byte> data, IReadOnlyList<string> filters, IReadOnlyList<PdfDictionary?> parameters, out string? imageFilter, PdfReadBudget? budget = null)
    {
        imageFilter = null;
        var current = data;
        for (var i = 0; i < filters.Count; i++)
        {
            var parms = i < parameters.Count ? parameters[i] : null;
            switch (filters[i])
            {
                case "FlateDecode" or "Fl":
                    current = Predictor(Flate(current, budget), parms);
                    break;
                case "LZWDecode" or "LZW":
                    current = Predictor(Lzw(current.Span, IntegerOf(parms, "EarlyChange", 1), budget), parms);
                    break;
                case "ASCIIHexDecode" or "AHx":
                    current = AsciiHex(current.Span);
                    break;
                case "ASCII85Decode" or "A85":
                    current = Ascii85(current.Span);
                    budget?.CheckDecodedLength(current.Length);
                    break;
                case "RunLengthDecode" or "RL":
                    current = RunLength(current.Span, budget);
                    break;
                case "Crypt":
                    break; // identity: the security handler has already decrypted the stream
                case "CCITTFaxDecode" or "CCF":
                    current = CcittFilter.Decode(current, parms, budget);
                    break;
                case "JBIG2Decode":
                    current = Jbig2Filter.Decode(current, parms, budget);
                    break;
                case "DCTDecode" or "DCT" or "JPXDecode":
                    imageFilter = filters[i];
                    return current;
                default:
                    throw new PdfReadException($"Unknown stream filter /{filters[i]}.");
            }
        }

        return current;
    }

    private static int IntegerOf(PdfDictionary? parms, string key, int fallback) => parms?[key] is PdfNumber number ? (int)number.Value : fallback;

    /// <summary>zlib data, or raw deflate when the header is missing; a corrupt tail keeps what decoded before it.</summary>
    public static byte[] Flate(ReadOnlyMemory<byte> memory, PdfReadBudget? budget = null)
    {
        // Leading whitespace or garbage before the zlib header happens in the wild.
        var span = memory.Span;
        var start = 0;
        while (start < span.Length && PdfLexer.IsWhitespace(span[start]))
            start++;
        memory = memory[start..];
        var data = memory.Span;
        if (data.Length == 0)
            return [];

        var hasZlibHeader = data.Length >= 2 && (data[0] & 0x0F) == 8 && ((data[0] << 8) | data[1]) % 31 == 0;
        // Read in place when the data is an array (the file, or a decrypted copy), and inflated into pooled memory:
        // the one array left is the result, at its size.
        using var input = MemoryMarshal.TryGetArray(memory, out var segment)
            ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(memory.ToArray(), writable: false);
        using var output = new PooledOutputStream();
        try
        {
            using Stream inflater = hasZlibHeader ? new ZLibStream(input, CompressionMode.Decompress) : new DeflateStream(input, CompressionMode.Decompress);
            var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
            try
            {
                int read;
                while ((read = inflater.Read(buffer, 0, buffer.Length)) > 0)
                {
                    budget?.CheckDecodedLength(output.Length + read);
                    budget?.CheckTime();
                    output.Write(buffer, 0, read);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            // Truncated or corrupt: what was inflated so far is what readers show too. Most corrupt data is an
            // InvalidDataException, but zlib reports some as a ZLibException, an IOException ("an unexpected error code").
            // The streams here are in memory, so no other IOException can come from them.
        }

        return output.ToArray();
    }

    /// <summary>Applies a PNG (≥ 10) or TIFF (2) predictor from the decode parameters, if any.</summary>
    public static ReadOnlyMemory<byte> Predictor(byte[] data, PdfDictionary? parms)
    {
        var predictor = IntegerOf(parms, "Predictor", 1);
        if (predictor <= 1)
            return data;
        var colors = Math.Max(1, IntegerOf(parms, "Colors", 1));
        var bitsPerComponent = Math.Max(1, IntegerOf(parms, "BitsPerComponent", 8));
        var columns = Math.Max(1, IntegerOf(parms, "Columns", 1));
        var bytesPerPixel = Math.Max(1, colors * bitsPerComponent / 8);
        var rowLength = (columns * colors * bitsPerComponent + 7) / 8;

        if (predictor == 2)
        {
            if (bitsPerComponent == 8)
            {
                for (var row = 0; row + rowLength <= data.Length; row += rowLength)
                {
                    for (var i = bytesPerPixel; i < rowLength; i++)
                        data[row + i] += data[row + i - bytesPerPixel];
                }
            }

            return data; // other depths are rare; left as is
        }

        // PNG predictors: each row starts with its filter type byte.
        var rows = data.Length / (rowLength + 1);
        var output = new byte[rows * rowLength];
        var previous = new byte[rowLength];
        for (var r = 0; r < rows; r++)
        {
            var type = data[r * (rowLength + 1)];
            var source = data.AsSpan(r * (rowLength + 1) + 1, rowLength);
            var target = output.AsSpan(r * rowLength, rowLength);
            for (var i = 0; i < rowLength; i++)
            {
                var raw = source[i];
                var left = i >= bytesPerPixel ? target[i - bytesPerPixel] : (byte)0;
                var up = previous[i];
                var upLeft = i >= bytesPerPixel ? previous[i - bytesPerPixel] : (byte)0;
                target[i] = type switch
                {
                    1 => (byte)(raw + left),
                    2 => (byte)(raw + up),
                    3 => (byte)(raw + ((left + up) >> 1)),
                    4 => (byte)(raw + Paeth(left, up, upLeft)),
                    _ => raw,
                };
            }

            target.CopyTo(previous);
        }

        return output;

        static byte Paeth(byte a, byte b, byte c)
        {
            var p = a + b - c;
            var pa = Math.Abs(p - a);
            var pb = Math.Abs(p - b);
            var pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }
    }

    /// <summary>LZW as PDF and TIFF use it: 9 to 12 bit codes, most significant bit first, clear 256, end 257.</summary>
    public static byte[] Lzw(ReadOnlySpan<byte> data, int earlyChange, PdfReadBudget? budget = null)
    {
        var output = new MemoryStream(data.Length * 3);
        var dictionary = new List<byte[]>(4096);
        void Reset()
        {
            dictionary.Clear();
            for (var i = 0; i < 256; i++)
                dictionary.Add([(byte)i]);
            dictionary.Add([]); // 256 clear
            dictionary.Add([]); // 257 end
        }

        Reset();
        var codeLength = 9;
        byte[]? previous = null;
        var bitBuffer = 0L;
        var bitCount = 0;
        var position = 0;
        while (true)
        {
            while (bitCount < codeLength && position < data.Length)
            {
                bitBuffer = (bitBuffer << 8) | data[position++];
                bitCount += 8;
            }

            if (bitCount < codeLength)
                break;
            var code = (int)((bitBuffer >> (bitCount - codeLength)) & ((1 << codeLength) - 1));
            bitCount -= codeLength;

            if (code == 256)
            {
                Reset();
                codeLength = 9;
                previous = null;
                continue;
            }

            if (code == 257)
                break;

            byte[] entry;
            if (code < dictionary.Count)
            {
                entry = dictionary[code];
                if (previous is not null)
                    dictionary.Add([.. previous, entry[0]]);
            }
            else if (previous is not null)
            {
                entry = [.. previous, previous[0]];
                dictionary.Add(entry);
            }
            else
            {
                break; // corrupt
            }

            if (budget is not null)
            {
                budget.CheckDecodedLength(output.Length + entry.Length);
                if ((output.Length & 0xFFFF) < entry.Length)
                    budget.CheckTime(); // about once per 64 KiB written
            }

            output.Write(entry, 0, entry.Length);
            previous = entry;
            var limit = dictionary.Count + earlyChange;
            if (limit >= 4096)
            {
                codeLength = 12;
            }
            else if (limit >= 2048)
            {
                codeLength = 12;
            }
            else if (limit >= 1024)
            {
                codeLength = 11;
            }
            else if (limit >= 512)
            {
                codeLength = 10;
            }
        }

        return output.ToArray();
    }

    public static byte[] AsciiHex(ReadOnlySpan<byte> data)
    {
        var output = new List<byte>(data.Length / 2);
        var high = -1;
        foreach (var b in data)
        {
            if (b == (byte)'>')
                break;
            if (!PdfLexer.TryHex(b, out var nibble))
                continue;
            if (high < 0)
            {
                high = nibble;
            }
            else
            {
                output.Add((byte)((high << 4) | nibble));
                high = -1;
            }
        }

        if (high >= 0)
            output.Add((byte)(high << 4));
        return [.. output];
    }

    public static byte[] Ascii85(ReadOnlySpan<byte> data)
    {
        var output = new List<byte>(data.Length * 4 / 5);
        var group = new uint[5];
        var count = 0;
        var i = 0;
        if (data.Length >= 2 && data[0] == (byte)'<' && data[1] == (byte)'~')
            i = 2;
        for (; i < data.Length; i++)
        {
            var b = data[i];
            if (PdfLexer.IsWhitespace(b))
                continue;
            if (b == (byte)'~')
                break;
            if (b == (byte)'z' && count == 0)
            {
                output.AddRange([0, 0, 0, 0]);
                continue;
            }

            if (b is < (byte)'!' or > (byte)'u')
                continue;
            group[count++] = (uint)(b - (byte)'!');
            if (count == 5)
            {
                Emit(5);
                count = 0;
            }
        }

        if (count > 0)
        {
            for (var k = count; k < 5; k++)
                group[k] = 84;
            Emit(count);
        }

        return [.. output];

        void Emit(int n)
        {
            var value = 0u;
            foreach (var g in group)
                value = value * 85 + g;
            Span<byte> bytes = [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
            for (var k = 0; k < n - 1; k++)
                output.Add(bytes[k]);
        }
    }

    public static byte[] RunLength(ReadOnlySpan<byte> data, PdfReadBudget? budget = null)
    {
        var output = new List<byte>(data.Length * 2);
        var i = 0;
        while (i < data.Length)
        {
            var length = data[i++];
            if (length == 128)
                break;
            budget?.CheckDecodedLength(output.Count + (length < 128 ? length + 1 : 257 - length));
            if (length < 128)
            {
                var n = Math.Min(length + 1, data.Length - i);
                for (var k = 0; k < n; k++)
                    output.Add(data[i + k]);
                i += n;
            }
            else if (i < data.Length)
            {
                var b = data[i++];
                for (var k = 0; k < 257 - length; k++)
                    output.Add(b);
            }
        }

        return [.. output];
    }
}
