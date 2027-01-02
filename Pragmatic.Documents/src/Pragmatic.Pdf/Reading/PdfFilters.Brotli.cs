using System.Buffers;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace Pragmatic.Pdf.Reading;

// The Brotli filter, /BrotliDecode: RFC 7932 data, the PDF Association's proposed extension to ISO 32000-2, with the decode
// parameters of FlateDecode. The decoder is the runtime's own, as zlib is for Flate.
internal static partial class PdfFilters
{
    /// <summary>Brotli data; a corrupt or truncated tail keeps what decoded before it, as <see cref="Flate" /> does.</summary>
    public static byte[] Brotli(ReadOnlyMemory<byte> memory, PdfReadBudget? budget = null)
    {
        var buffer = ArrayPool<byte>.Shared.Rent((int)Math.Clamp(memory.Length * 4L, 4096, 1 << 20));
        try
        {
            var length = 0;
            using var input = MemoryMarshal.TryGetArray(memory, out var segment)
                ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, writable: false)
                : new MemoryStream(memory.ToArray(), writable: false);
            try
            {
                using var decoder = new BrotliStream(input, CompressionMode.Decompress);
                int read;
                while ((read = decoder.Read(buffer, length, buffer.Length - length)) > 0)
                {
                    budget?.CheckDecodedLength(length + (long)read);
                    budget?.CheckTime();
                    length += read;
                    if (length == buffer.Length)
                        buffer = Grow(buffer, length);
                }
            }
            catch (Exception e) when (e is InvalidOperationException or InvalidDataException)
            {
                // Corrupt or cut short: the Brotli decoder reports both as invalid data. What decoded so far is kept.
            }

            return buffer.AsSpan(0, length).ToArray();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
