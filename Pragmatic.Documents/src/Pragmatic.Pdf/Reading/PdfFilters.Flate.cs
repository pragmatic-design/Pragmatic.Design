using System.Buffers;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace Pragmatic.Pdf.Reading;

// The Flate filter (ISO 32000-1 §7.4.4): into an array of the data's size, or into a pooled one a caller hands back.
internal static partial class PdfFilters
{
    /// <summary>zlib data, or raw deflate when the header is missing; a corrupt tail keeps what decoded before it.</summary>
    public static byte[] Flate(ReadOnlyMemory<byte> memory, PdfReadBudget? budget = null)
    {
        var rented = FlatePooled(memory, budget, out var length);
        try
        {
            return rented.AsSpan(0, length).ToArray(); // the one array left is the result, at its size
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>
    ///     As <see cref="Flate" />, into an array rented from the shared pool, its first <paramref name="length" /> bytes the
    ///     data: the caller returns it, and nothing may keep a view of it after.
    /// </summary>
    public static byte[] FlatePooled(ReadOnlyMemory<byte> memory, PdfReadBudget? budget, out int length)
    {
        // Leading whitespace or garbage before the zlib header happens in the wild.
        var span = memory.Span;
        var start = 0;
        while (start < span.Length && PdfLexer.IsWhitespace(span[start]))
            start++;
        memory = memory[start..];
        var data = memory.Span;
        length = 0;
        // Deflated content is commonly a quarter to a fifth of its size: the first guess rarely grows.
        var buffer = ArrayPool<byte>.Shared.Rent((int)Math.Clamp(data.Length * 4L, 4096, 1 << 20));
        if (data.Length == 0)
            return buffer;

        var hasZlibHeader = data.Length >= 2 && (data[0] & 0x0F) == 8 && ((data[0] << 8) | data[1]) % 31 == 0;
        // Read in place when the data is an array (the file, or a decrypted copy).
        using var input = MemoryMarshal.TryGetArray(memory, out var segment)
            ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(memory.ToArray(), writable: false);
        try
        {
            using Stream inflater = hasZlibHeader ? new ZLibStream(input, CompressionMode.Decompress) : new DeflateStream(input, CompressionMode.Decompress);
            int read;
            while ((read = inflater.Read(buffer, length, buffer.Length - length)) > 0)
            {
                budget?.CheckDecodedLength(length + (long)read);
                budget?.CheckTime();
                length += read;
                if (length == buffer.Length)
                    buffer = Grow(buffer, length);
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            // Truncated or corrupt: what was inflated so far is what readers show too. Most corrupt data is an
            // InvalidDataException, but zlib reports some as a ZLibException, an IOException ("an unexpected error code").
            // The streams here are in memory, so no other IOException can come from them.
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(buffer); // a budget refusal: the buffer goes back before the exception goes on
            throw;
        }

        return buffer;
    }

    private static byte[] Grow(byte[] buffer, int length)
    {
        if (length >= Array.MaxLength)
            throw new PdfReadException($"A stream inflates to more than {Array.MaxLength} bytes, more than an array can hold.");
        var larger = ArrayPool<byte>.Shared.Rent((int)Math.Min((long)buffer.Length * 2, Array.MaxLength));
        buffer.AsSpan(0, length).CopyTo(larger);
        ArrayPool<byte>.Shared.Return(buffer);
        return larger;
    }
}
