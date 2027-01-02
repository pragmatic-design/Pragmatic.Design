using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;
using UglyToad.PdfPig;

namespace Pragmatic.Pdf.Tests.Writing;

/// <summary>
///     The object writer against an independent reader: a file it writes is one PdfPig opens, with the
///     pages, sizes and information it was given, and the same bytes every time.
/// </summary>
public class PdfFileWriterTests
{
    private const double A4Width = 595.276;
    private const double A4Height = 841.89;

    [Fact]
    public void Writes_a_file_an_independent_reader_opens_with_its_pages_and_information()
    {
        var bytes = WriteTwoEmptyPages();

        using var document = UglyToad.PdfPig.PdfDocument.Open(bytes);

        Assert.Equal(2, document.NumberOfPages);
        var first = document.GetPage(1);
        Assert.Equal(A4Width, first.Width, 3);
        Assert.Equal(A4Height, first.Height, 3);
        Assert.Equal(A4Height, document.GetPage(2).Width, 3); // the second is landscape
        Assert.Equal("Two pages", document.Information.Title);
        Assert.Equal("Pragmatic", document.Information.Producer);
    }

    [Fact]
    public void The_cross_reference_table_points_at_every_object_so_nothing_needs_repair()
    {
        var bytes = WriteTwoEmptyPages();

        // PdfPig's default parsing rebuilds a broken table without a word: strict parsing does not.
        using (var strict = UglyToad.PdfPig.PdfDocument.Open(bytes, new ParsingOptions { UseLenientParsing = false }))
            Assert.Equal(2, strict.NumberOfPages);

        var reader = PdfDocumentReader.Open(bytes);
        Assert.False(reader.WasRepaired);
        Assert.Equal(2, reader.PageCount);
    }

    [Fact]
    public void Writes_the_same_bytes_for_the_same_objects()
    {
        Assert.Equal(WriteTwoEmptyPages(), WriteTwoEmptyPages());
    }

    [Fact]
    public void Writes_to_a_stream_that_cannot_seek()
    {
        using var forward = new ForwardOnlyStream();
        using (var writer = new PdfDocumentWriter(forward))
        {
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, A4Width, A4Height)));
            writer.Finish();
        }

        using var document = UglyToad.PdfPig.PdfDocument.Open(forward.ToArray());
        Assert.Equal(1, document.NumberOfPages);
    }

    [Fact]
    public void A_compressed_stream_reads_back_as_its_content()
    {
        var content = "72 72 100 50 re S"u8.ToArray();
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var stream = writer.File.WriteStream(new PdfDictionary(), content);
            writer.AddPage(new PdfDictionary()
                .Set("MediaBox", PdfArray.OfNumbers(0, 0, A4Width, A4Height))
                .Set("Contents", stream));
            writer.Finish();
        }

        using var document = UglyToad.PdfPig.PdfDocument.Open(output.ToArray());
        var page = document.GetPage(1);
        var operations = page.Operations.Select(o => o.Operator).ToList();
        Assert.Equal(["re", "S"], operations);
    }

    /// <summary>
    ///     An empty stream compressed is still a zlib stream: a header and an empty final block. The compressor writes nothing
    ///     when it is given nothing, and a <c>/FlateDecode</c> stream of no bytes is one MuPDF reports as truncated.
    /// </summary>
    [Fact]
    public void An_empty_stream_compressed_is_a_whole_zlib_stream()
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var stream = writer.File.WriteStream(new PdfDictionary(), []);
            writer.AddPage(new PdfDictionary()
                .Set("MediaBox", PdfArray.OfNumbers(0, 0, A4Width, A4Height))
                .Set("Contents", stream));
            writer.Finish();
        }

        var text = System.Text.Encoding.Latin1.GetString(output.ToArray());
        Assert.DoesNotContain("/Length 0", text, StringComparison.Ordinal);
        var reader = PdfDocumentReader.Open(output.ToArray());
        var contents = (PdfStream)reader.Resolve(reader.Pages[0].Dictionary["Contents"])!;
        using var inflated = new System.IO.Compression.ZLibStream(new MemoryStream(contents.Raw.ToArray()), System.IO.Compression.CompressionMode.Decompress);
        Assert.Equal(-1, inflated.ReadByte());
    }

    [Fact]
    public void Refuses_to_finish_with_an_allocated_object_never_written()
    {
        using var output = new MemoryStream();
        using var writer = new PdfDocumentWriter(output);
        writer.File.Allocate();
        writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, A4Width, A4Height)));

        Assert.Throws<InvalidOperationException>(() => writer.Finish());
    }

    [Fact]
    public void Names_and_strings_escape_what_the_syntax_needs()
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        new PdfName("A B/C#1").WriteTo(buffer);
        Assert.Equal("/A#20B#2FC#231", System.Text.Encoding.ASCII.GetString(buffer.WrittenSpan));

        buffer.ResetWrittenCount();
        PdfString.FromText("Hi").WriteTo(buffer);
        Assert.Equal("<4869>", System.Text.Encoding.ASCII.GetString(buffer.WrittenSpan));

        buffer.ResetWrittenCount();
        PdfString.FromText("é").WriteTo(buffer);
        Assert.Equal("<FEFF00E9>", System.Text.Encoding.ASCII.GetString(buffer.WrittenSpan));

        buffer.ResetWrittenCount();
        PdfNumber.Of(0.30000001).WriteTo(buffer);
        Assert.Equal("0.3", System.Text.Encoding.ASCII.GetString(buffer.WrittenSpan));
    }

    private static byte[] WriteTwoEmptyPages()
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, A4Width, A4Height)));
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, A4Height, A4Width)));
            writer.Finish(new PdfDictionary().SetText("Title", "Two pages").SetText("Producer", "Pragmatic"));
        }

        return output.ToArray();
    }

    /// <summary>A stream that only appends, as a network response would: the writer must never seek.</summary>
    private sealed class ForwardOnlyStream : Stream
    {
        private readonly MemoryStream _inner = new();

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public byte[] ToArray() => _inner.ToArray();

        public override void Write(ReadOnlySpan<byte> buffer) => _inner.Write(buffer);

        public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
