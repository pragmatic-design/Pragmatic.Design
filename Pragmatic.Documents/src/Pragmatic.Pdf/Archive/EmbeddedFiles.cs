using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Archive;

/// <summary>
///     Embedded files (ISO 32000-1 §7.11.4): the embedded file stream with its parameters, the file specification that names
///     it, and the name tree the catalog lists them in. Shared by a document being rendered and by an edit of an opened one.
/// </summary>
internal static class EmbeddedFiles
{
    private static readonly Comparer<byte[]> KeyOrder = Comparer<byte[]>.Create(static (x, y) => x.AsSpan().SequenceCompareTo(y));

    /// <summary>Writes the embedded file stream and its file specification; returns the specification's reference.</summary>
    public static PdfReference WriteSpecification(IPdfObjectWriter file, PdfAttachment attachment, DateTimeOffset modified, PdfCompression compression)
    {
        // MD5 because ISO 32000-1 §7.11.4 names it for /CheckSum: an integrity check of the bytes, not a security measure.
        var checksum = MD5.HashData(attachment.Content.Span);
        var parameters = new PdfDictionary()
            .Set("Size", attachment.Content.Length)
            .Set("ModDate", new PdfString(Encoding.ASCII.GetBytes(FormatDate(modified))))
            .Set("CheckSum", new PdfString(checksum));
        var stream = file.WriteStream(new PdfDictionary()
            .Set("Type", "EmbeddedFile")
            .Set("Subtype", attachment.MimeType)
            .Set("Params", parameters), attachment.Content.Span, compression);

        var specification = new PdfDictionary()
            .Set("Type", "Filespec")
            .SetText("F", attachment.FileName)
            .SetText("UF", attachment.FileName)
            .Set("EF", new PdfDictionary().Set("F", stream).Set("UF", stream));
        if (attachment.Description is { } description)
            specification.SetText("Desc", description);
        if (attachment.Relationship != PdfAttachmentRelationship.Unspecified)
            specification.Set("AFRelationship", attachment.Relationship.ToString());
        return file.Write(specification);
    }

    /// <summary>A name tree of one node: the entries sorted by key bytes, as a name tree must be.</summary>
    public static PdfDictionary NameTree(IEnumerable<(byte[] Key, PdfObject Value)> entries)
    {
        var names = new PdfArray();
        foreach (var (key, value) in entries.OrderBy(static e => e.Key, KeyOrder))
            names.Add(new PdfString(key)).Add(value);
        return new PdfDictionary().Set("Names", names);
    }

    /// <summary>The key a file name has in the name tree: the bytes of its text string, PDFDocEncoding or UTF-16BE.</summary>
    public static byte[] Key(string fileName) => PdfString.FromText(fileName).Bytes.ToArray();

    /// <summary><c>D:YYYYMMDDHHmmSS</c> and the offset, the date string of ISO 32000-1 §7.9.4.</summary>
    public static string FormatDate(DateTimeOffset date)
    {
        var text = date.ToString("'D:'yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var offset = date.Offset;
        if (offset == TimeSpan.Zero)
            return text + "Z";
        return text + string.Create(CultureInfo.InvariantCulture, $"{(offset < TimeSpan.Zero ? '-' : '+')}{Math.Abs(offset.Hours):00}'{Math.Abs(offset.Minutes):00}'");
    }
}
