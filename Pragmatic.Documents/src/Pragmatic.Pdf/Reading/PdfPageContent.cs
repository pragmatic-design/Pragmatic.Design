using System.Buffers;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Reading;

/// <summary>A page's content (ISO 32000-1 §7.8.2): its one stream decoded, or its streams decoded and joined as one.</summary>
internal static class PdfPageContent
{
    public static ReadOnlyMemory<byte> Read(PdfDocumentReader reader, PdfPage page) => reader.Resolve(page.Dictionary["Contents"]) switch
    {
        PdfStream stream => stream.Decode(),
        PdfArray array => Concatenate(reader, array),
        _ => ReadOnlyMemory<byte>.Empty,
    };

    /// <summary>
    ///     The content as <see cref="Read" /> gives it, for a caller that walks it once: deflated streams are inflated into
    ///     rented arrays, and several are joined in one, so a page read leaves no copy of its content behind.
    /// </summary>
    public static PooledBytes ReadPooled(PdfDocumentReader reader, PdfPage page)
    {
        switch (reader.Resolve(page.Dictionary["Contents"]))
        {
            case PdfStream stream:
                return stream.DecodePooled();
            case PdfArray array:
                var joined = ArrayPool<byte>.Shared.Rent(4096);
                var at = 0;
                try
                {
                    for (var i = 0; i < array.Count; i++)
                    {
                        if (reader.Resolve(array[i]) is not PdfStream stream)
                            continue;
                        using var part = stream.DecodePooled();
                        var total = (long)at + part.Memory.Length + 1;
                        reader.Budget.CheckContentLength(total); // the same stream named many times is joined many times
                        if (total > joined.Length)
                            joined = Grow(joined, at, total);
                        part.Memory.Span.CopyTo(joined.AsSpan(at));
                        at += part.Memory.Length;
                        joined[at++] = (byte)'\n'; // streams divide at token boundaries: whitespace between them keeps it so
                    }
                }
                catch
                {
                    ArrayPool<byte>.Shared.Return(joined); // a part past the budget or the file: the array goes back first
                    throw;
                }

                return new PooledBytes(new ReadOnlyMemory<byte>(joined, 0, at), joined);
            default:
                return new PooledBytes(ReadOnlyMemory<byte>.Empty, null);
        }
    }

    private static byte[] Grow(byte[] joined, int length, long needed)
    {
        if (needed > Array.MaxLength)
            throw new PdfReadException($"A page's content joins to {needed} bytes, more than an array can hold.");
        var larger = ArrayPool<byte>.Shared.Rent((int)Math.Min(Math.Max(needed, (long)joined.Length * 2), Array.MaxLength));
        joined.AsSpan(0, length).CopyTo(larger);
        ArrayPool<byte>.Shared.Return(joined);
        return larger;
    }

    private static ReadOnlyMemory<byte> Concatenate(PdfDocumentReader reader, PdfArray array)
    {
        var parts = new List<ReadOnlyMemory<byte>>(array.Count);
        long total = 0;
        for (var i = 0; i < array.Count; i++)
        {
            if (reader.Resolve(array[i]) is not PdfStream stream)
                continue;
            var decoded = stream.Decode();
            total += decoded.Length + 1;
            reader.Budget.CheckContentLength(total); // the same stream named many times is joined many times
            parts.Add(decoded);
        }

        var joined = new byte[total];
        var at = 0;
        foreach (var part in parts)
        {
            part.Span.CopyTo(joined.AsSpan(at));
            at += part.Length;
            joined[at++] = (byte)'\n'; // streams divide at token boundaries: whitespace between them keeps it so
        }

        return joined;
    }
}
