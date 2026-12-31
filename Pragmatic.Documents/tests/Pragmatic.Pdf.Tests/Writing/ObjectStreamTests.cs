using System.Buffers;
using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;
using UglyToad.PdfPig;

namespace Pragmatic.Pdf.Tests.Writing;

/// <summary>
///     A writer made with object streams puts every object that is not a stream into compressed object streams and ends
///     the file with a cross-reference stream (§7.5.7, §7.5.8): the file opens in our reader and in an independent one,
///     with every object as it was written, encrypted or not, and the same bytes every time.
/// </summary>
public class ObjectStreamTests
{
    // More than one object stream's worth, so the file has several and the last one is partial.
    private const int Extra = 250;

    [Theory]
    [InlineData(PdfCompression.Flate)]
    [InlineData(PdfCompression.None)]
    public void Every_object_reads_back_from_the_object_streams(PdfCompression compression)
    {
        var bytes = Write(compression, out var extras);

        var reader = PdfDocumentReader.Open(bytes);
        Assert.False(reader.WasRepaired, "the cross-reference stream points at every object");
        Assert.Equal(2, reader.PageCount);
        Assert.Equal("Two pages", Encoding.ASCII.GetString(reader.Get<PdfString>(reader.Info, "Title")!.Bytes.Span));
        foreach (var (reference, value) in extras)
            Assert.Equal(Text(value), Text(reader.GetObject(reference)));

        var text = Encoding.Latin1.GetString(bytes);
        Assert.Contains("/Type /ObjStm", text, StringComparison.Ordinal);
        Assert.Contains("/Type /XRef", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\nxref\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\ntrailer\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void An_independent_reader_opens_it_without_repairing_it()
    {
        // PdfPig's default parsing rebuilds a broken cross-reference without a word: strict parsing does not.
        using var document = UglyToad.PdfPig.PdfDocument.Open(Write(PdfCompression.Flate, out _), new ParsingOptions { UseLenientParsing = false });

        Assert.Equal(2, document.NumberOfPages);
        Assert.Equal(595, document.GetPage(1).Width, 0);
        Assert.Equal("Two pages", document.Information.Title);
    }

    [Fact]
    public void The_objects_take_far_less_room_than_written_one_by_one()
    {
        var classic = Write(null, out _);
        var compressed = Write(PdfCompression.Flate, out _);

        Assert.True(compressed.Length * 3 < classic.Length, $"{compressed.Length} bytes in object streams against {classic.Length} written one by one");
    }

    [Fact]
    public void Writes_the_same_bytes_for_the_same_objects()
    {
        Assert.Equal(Write(PdfCompression.Flate, out _), Write(PdfCompression.Flate, out _));
    }

    [Theory]
    [InlineData("user")]
    [InlineData("owner")]
    public void An_encrypted_file_reads_back_its_strings_through_the_object_streams(string password)
    {
        var bytes = WriteEncrypted();

        var reader = PdfDocumentReader.Open(bytes, password);
        Assert.True(reader.IsEncrypted);
        Assert.Equal("Sealed", Encoding.ASCII.GetString(reader.Get<PdfString>(reader.Info, "Title")!.Bytes.Span));
        Assert.Equal("Inside", Encoding.ASCII.GetString(reader.Get<PdfString>(reader.Pages[0].Dictionary, "Note")!.Bytes.Span));
        Assert.DoesNotContain("Sealed", Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void An_encrypted_file_opens_in_an_independent_reader_with_the_password()
    {
        using var document = UglyToad.PdfPig.PdfDocument.Open(WriteEncrypted(), new ParsingOptions { Password = "user" });

        Assert.Equal(1, document.NumberOfPages);
        Assert.Equal("Sealed", document.Information.Title);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(PdfCompression.Flate)]
    public void A_direct_object_reads_back_with_its_string(PdfCompression? objectStreams)
    {
        using var output = new MemoryStream();
        PdfReference direct;
        using (var writer = new PdfDocumentWriter(output, objectStreams))
        {
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 595, 842)));
            direct = writer.File.Allocate();
            var body = writer.File.BeginDirectObject(direct);
            body.Write("<</Type /Probe /N 7 /Alt "u8);
            writer.File.WriteDirectValue(PdfString.FromText("Größe"));
            body.Write(">>"u8);
            writer.File.EndDirectObject();
            writer.Finish();
        }

        var value = Assert.IsType<PdfDictionary>(PdfDocumentReader.Open(output.ToArray()).GetObject(direct));
        Assert.Equal("Probe", (value["Type"] as PdfName)?.Value);
        Assert.Equal(7, (value["N"] as PdfNumber)?.Value);
        Assert.Equal(Text(PdfString.FromText("Größe")), Text(value["Alt"]!));
    }

    // Past every first size: thousands of objects (the offset table's first array, the cross-reference rows' first
    // chunk) and one object of tens of kilobytes (the batch's first buffer), as a table's element with a child per row.
    [Theory]
    [InlineData(PdfCompression.Flate)]
    [InlineData(PdfCompression.None)]
    public void A_file_of_thousands_of_objects_and_one_large_one_reads_back_whole(PdfCompression compression)
    {
        using var output = new MemoryStream();
        var small = new List<PdfReference>();
        PdfReference large;
        var kids = new PdfArray();
        using (var writer = new PdfDocumentWriter(output, compression))
        {
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 595, 842)));
            for (var i = 0; i < 3000; i++)
                small.Add(writer.File.Write(new PdfDictionary().Set("K", i)));
            foreach (var reference in small)
                kids.Add(reference);
            large = writer.File.Write(new PdfDictionary().Set("Type", "StructElem").Set("K", kids));
            writer.Finish();
        }

        var reader = PdfDocumentReader.Open(output.ToArray());
        Assert.False(reader.WasRepaired);
        for (var i = 0; i < small.Count; i++)
            Assert.Equal(i, (Assert.IsType<PdfDictionary>(reader.GetObject(small[i]))["K"] as PdfNumber)?.Value);
        Assert.Equal(Text(kids), Text(Assert.IsType<PdfDictionary>(reader.GetObject(large))["K"]!));
    }

    private static byte[] Write(PdfCompression? objectStreams, out List<(PdfReference Reference, PdfObject Value)> extras)
    {
        extras = [];
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output, objectStreams))
        {
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 595, 842)));
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 842, 595)));
            writer.File.WriteStream(new PdfDictionary(), "72 72 100 50 re S"u8);
            for (var i = 0; i < Extra; i++)
            {
                // Shaped like a structure element: the objects a tagged document has by the thousand.
                var value = new PdfDictionary().Set("Type", "StructElem").Set("S", "P").Set("K", i).SetText("ActualText", "Cell " + i);
                extras.Add((writer.File.Write(value), value));
            }

            writer.Finish(new PdfDictionary().SetText("Title", "Two pages").SetText("Producer", "Pragmatic"));
        }

        return output.ToArray();
    }

    private static byte[] WriteEncrypted()
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output, PdfCompression.Flate))
        {
            writer.File.UseStandardEncryption(new PdfEncryption { UserPassword = "user", OwnerPassword = "owner" });
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 595, 842)).SetText("Note", "Inside"));
            writer.Finish(new PdfDictionary().SetText("Title", "Sealed"));
        }

        return output.ToArray();
    }

    private static string Text(PdfObject value)
    {
        var output = new ArrayBufferWriter<byte>();
        value.WriteTo(output);
        return Encoding.Latin1.GetString(output.WrittenSpan);
    }
}
