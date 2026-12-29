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
