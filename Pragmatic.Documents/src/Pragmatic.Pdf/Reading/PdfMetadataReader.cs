using System.Text;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Reading;

/// <summary>The <see cref="PdfMetadata" /> of a read file: its document information dictionary, and the XMP packet of its catalog.</summary>
internal static class PdfMetadataReader
{
    public static PdfMetadata Read(PdfDocumentReader reader)
    {
        var info = reader.Info;
        return new PdfMetadata
        {
            Title = Text(reader, info, "Title"),
            Author = Text(reader, info, "Author"),
            Subject = Text(reader, info, "Subject"),
            Keywords = Text(reader, info, "Keywords"),
            Creator = Text(reader, info, "Creator"),
            Producer = Text(reader, info, "Producer"),
            Created = PdfDate.Parse(Text(reader, info, "CreationDate")),
            Modified = PdfDate.Parse(Text(reader, info, "ModDate")),
            Xmp = Xmp(reader),
        };
    }

    private static string? Text(PdfDocumentReader reader, PdfDictionary? info, string key)
        => reader.Get<PdfString>(info, key) is { } value ? PdfTextString.Decode(value.Bytes.Span) : null;

    private static string? Xmp(PdfDocumentReader reader)
    {
        if (reader.Get<PdfStream>(reader.Catalog, "Metadata") is not { } stream)
            return null;
        var bytes = stream.Decode().Span;
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
            bytes = bytes[3..];
        return Encoding.UTF8.GetString(bytes);
    }
}
