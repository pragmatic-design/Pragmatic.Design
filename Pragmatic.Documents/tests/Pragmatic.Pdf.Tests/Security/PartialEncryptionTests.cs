using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using UglyToad.PdfPig;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Security;

/// <summary>
///     Encryption that leaves part of the file readable: <c>/EncryptMetadata false</c> keeps the XMP stream in the clear and
///     everything else encrypted; <c>/EFF</c> encrypts the embedded files only. Each is read back by our reader, which must
///     not decrypt what was never encrypted, and the bytes show what is in the clear and what is not.
/// </summary>
public class PartialEncryptionTests
{
    private const string Xmp = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"/></x:xmpmeta>";
    private static readonly byte[] Csv = Encoding.UTF8.GetBytes("item,amount\nwidgets,12\n");

    [Theory]
    [InlineData(PdfEncryptionAlgorithm.Aes256)]
    [InlineData(PdfEncryptionAlgorithm.Aes128)]
    public void Metadata_left_in_the_clear_is_readable_and_the_rest_is_not(PdfEncryptionAlgorithm algorithm)
    {
        var source = Sheets(1, xmp: Encoding.UTF8.GetBytes(Xmp));
        var saved = Ok(Open(source).Save(new PdfSaveOptions
        {
            Encryption = Encryption(algorithm) with { EncryptMetadata = false }, RecompressStreams = false,
        }));

        var text = Encoding.Latin1.GetString(saved);
        Assert.Contains(Xmp, text, StringComparison.Ordinal);
        Assert.Contains("/EncryptMetadata false", text, StringComparison.Ordinal);
        Assert.DoesNotContain("A sheets", text, StringComparison.Ordinal);

        var reopened = Open(saved, "user");
        Assert.Equal("Sheet 1 of A", Ok(reopened.ExtractText(1)).Trim());
        var reader = PdfDocumentReader.Open(saved, new PdfCredentials("user"));
        var metadata = Assert.IsType<PdfStream>(reader.Resolve(reader.Catalog["Metadata"]));
        Assert.Equal(Xmp, Encoding.UTF8.GetString(metadata.Decode().Span));

        using var pig = UglyToad.PdfPig.PdfDocument.Open(saved, new ParsingOptions { Password = "owner" });
        Assert.Equal("Sheet 1 of A", pig.GetPage(1).Text.Trim());
    }

    [Fact]
    public void Metadata_is_encrypted_by_default()
    {
        var source = Sheets(1, xmp: Encoding.UTF8.GetBytes(Xmp));
        var saved = Ok(Open(source).Save(new PdfSaveOptions { Encryption = Encryption(PdfEncryptionAlgorithm.Aes256), RecompressStreams = false }));

        Assert.DoesNotContain(Xmp, Encoding.Latin1.GetString(saved), StringComparison.Ordinal);
        var reader = PdfDocumentReader.Open(saved, new PdfCredentials("user"));
        Assert.Equal(Xmp, Encoding.UTF8.GetString(Assert.IsType<PdfStream>(reader.Resolve(reader.Catalog["Metadata"])).Decode().Span));
    }

    [Fact]
    public void Embedded_files_only_encrypts_the_attachments_and_nothing_else()
    {
        var document = Open(Sheets(1));
        Ok(document.AddAttachments([new PdfAttachment { FileName = "source.csv", Content = Csv, MimeType = "text/csv" }]));
        var saved = Ok(document.Save(new PdfSaveOptions
        {
            Encryption = Encryption(PdfEncryptionAlgorithm.Aes256) with { EmbeddedFilesOnly = true },
            RecompressStreams = false,
        }));

        var text = Encoding.Latin1.GetString(saved);
        // Strings are not encrypted: the title is its own bytes, written in hex as an encrypting writer writes every string.
        Assert.Contains(Convert.ToHexString("A sheets"u8), text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/EFF", text, StringComparison.Ordinal);
        Assert.Null(InflatedEmbeddedFile(saved)); // the attachment's bytes are not the deflated file: they are encrypted
        Assert.Equal(Csv, InflatedEmbeddedFile(Ok(document.Save(new PdfSaveOptions { RecompressStreams = false })))); // control: plain, they are

        var reopened = Open(saved, "user");
        Assert.Equal("Sheet 1 of A", Ok(reopened.ExtractText(1)).Trim());
        Assert.Equal(Csv, Ok(reopened.ReadAttachments()).Single().Content.ToArray());
    }

    /// <summary>The embedded file stream's bytes as they are in the file, inflated; null when they do not inflate.</summary>
    private static byte[]? InflatedEmbeddedFile(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var type = text.IndexOf("/EmbeddedFile", StringComparison.Ordinal);
        while (type >= 0 && text.AsSpan(type + "/EmbeddedFile".Length).StartsWith("s"))
            type = text.IndexOf("/EmbeddedFile", type + 1, StringComparison.Ordinal);
        Assert.True(type >= 0, "no embedded file stream in the file");
        var start = text.IndexOf("stream\n", type, StringComparison.Ordinal) + "stream\n".Length;
        var end = text.IndexOf("\nendstream", start, StringComparison.Ordinal);
        try
        {
            using var zlib = new System.IO.Compression.ZLibStream(new MemoryStream(pdf, start, end - start), System.IO.Compression.CompressionMode.Decompress);
            using var output = new MemoryStream();
            zlib.CopyTo(output);
            return output.ToArray();
        }
        // Encrypted bytes are new on every save. Most fail the zlib header check; about one save in a thousand has a header that
        // passes by chance, and the inflater then fails on the data instead, with an IOException (the runtime's internal
        // ZLibException); from a MemoryStream nothing else throws one.
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            return null;
        }
    }

    private static PdfEncryption Encryption(PdfEncryptionAlgorithm algorithm) => LegacyEncryptionWritingTests.Encryption(algorithm);
}
