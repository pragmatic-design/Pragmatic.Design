using System.Buffers.Binary;
using System.Text;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Extraction;

/// <summary>
///     JBIG2Decode images: the embedded streams of the decoder's references come out of the file as the pages jbig2dec
///     and PDFBox decode them to, in PDF's sense of 0 for black, with the segments of JBIG2Globals read before the page's.
///     A page past the file's limits is refused as a limit before it is allocated.
/// </summary>
public class Jbig2ImageTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Jbig2");
    private static readonly byte[] FileId = [0x97, 0x4A, 0x42, 0x32, 0x0D, 0x0A, 0x1A, 0x0A];

    // PDF embeds the segments alone (T.88 Annex D.3): the references that are whole JBIG2 files are not PDF data.
    public static TheoryData<string> EmbeddedStreams() =>
    [
        .. Directory.EnumerateFiles(Files, "*.jb2").Where(p => !File.ReadAllBytes(p).AsSpan().StartsWith(FileId))
            .Select(p => Path.GetFileNameWithoutExtension(p)).Order(),
    ];

    [Theory]
    [MemberData(nameof(EmbeddedStreams))]
    public void An_embedded_stream_comes_out_as_the_page_its_reference_holds(string name)
    {
        var (width, height, rows) = ReadPbm(Path.Combine(Files, name + ".pbm"));

        var image = Assert.Single(Ok(Open(Pdf(File.ReadAllBytes(Path.Combine(Files, name + ".jb2")), null, width, height)).ExtractImages()));

        Assert.Null(image.Filter);
        Assert.Equal(Samples(rows), image.Data.ToArray());
    }

    [Fact]
    public void The_symbol_dictionary_in_JBIG2Globals_is_read_before_the_page()
    {
        // jbig2enc's symbol mode for PDF: the dictionary is the globals, the page refers to it.
        var stream = File.ReadAllBytes(Path.Combine(Files, "jbig2enc-symbols-pdf.jb2"));
        var dictionary = 11 + (int)BinaryPrimitives.ReadUInt32BigEndian(stream.AsSpan(7));
        Assert.Equal(0, stream[4] & 0x3F); // the first segment is the symbol dictionary
        var (width, height, rows) = ReadPbm(Path.Combine(Files, "jbig2enc-symbols-pdf.pbm"));

        var image = Assert.Single(Ok(Open(Pdf(stream[dictionary..], stream[..dictionary], width, height)).ExtractImages()));

        Assert.Equal(Samples(rows), image.Data.ToArray());
    }

    [Fact]
    public void The_page_without_its_globals_is_an_error_not_a_blank_image()
    {
        var stream = File.ReadAllBytes(Path.Combine(Files, "jbig2enc-symbols-pdf.jb2"));
        var dictionary = 11 + (int)BinaryPrimitives.ReadUInt32BigEndian(stream.AsSpan(7));

        var failed = Open(Pdf(stream[dictionary..], null, 100, 100)).ExtractImages();

        Assert.True(failed.IsFailure);
        Assert.Equal("PDF_DAMAGED", failed.Error.Code);
    }

    [Fact]
    public void The_png_of_a_JBIG2_image_is_its_page_black_on_white()
    {
        const string name = "symbols-text";
        var (width, height, rows) = ReadPbm(Path.Combine(Files, name + ".pbm"));

        var image = Assert.Single(Ok(Open(Pdf(File.ReadAllBytes(Path.Combine(Files, name + ".jb2")), null, width, height)).ExtractImages()));
        var converted = image.ToPng();
        Assert.True(converted.IsSuccess, converted.IsFailure ? converted.Error.Reason : null);
        using var png = PngDecoder.Decode(converted.Value);

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var black = (rows[y][x / 8] >> (7 - x % 8) & 1) == 1;
                Assert.Equal(black ? 0 : 255, png.Pixels[(y * width + x) * 4]);
            }
        }
    }

    [Fact]
    public void A_page_past_the_decoded_length_limit_is_refused_before_it_is_allocated()
    {
        // A page information segment of 100,000 x 100,000 pixels, 1.25 GB at one bit each, past a 1 MB limit.
        var info = new byte[19];
        BinaryPrimitives.WriteInt32BigEndian(info, 100_000);
        BinaryPrimitives.WriteInt32BigEndian(info.AsSpan(4), 100_000);
        byte[] header = [0, 0, 0, 0, 48, 0, 1, 0, 0, 0, 19];
        var pdf = Pdf([.. header, .. info], null, 100_000, 100_000);
        var document = PdfDocument.Open(pdf, new PdfOpenOptions { Limits = new PdfReadLimits { MaxDecodedLength = 1024 * 1024 } }).Value;
        var before = GC.GetAllocatedBytesForCurrentThread();

        var failed = document.ExtractImages();

        Assert.True(failed.IsFailure);
        Assert.Equal("PDF_LIMIT_EXCEEDED", failed.Error.Code);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 16 * 1024 * 1024);
    }

    // The page as a PDF image's samples: 0 for black, the bits past the width white.
    private static byte[] Samples(byte[][] rows) => [.. rows.SelectMany(row => row.Select(b => (byte)~b))];

    private static byte[] Pdf(byte[] jbig2, byte[]? globals, int width, int height)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var dictionary = new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image").Set("Width", width).Set("Height", height)
                .Set("ColorSpace", "DeviceGray").Set("BitsPerComponent", 1).Set("Filter", "JBIG2Decode");
            if (globals is not null)
                dictionary.Set("DecodeParms", new PdfDictionary().Set("JBIG2Globals", writer.File.WriteStream(new PdfDictionary(), globals)));
            var image = writer.File.WriteStream(dictionary, jbig2, PdfCompression.None); // the segments as they are, under their own filter
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("XObject", new PdfDictionary().Set("Im0", image)))
                .Set("Contents", writer.File.WriteStream(new PdfDictionary(), Encoding.ASCII.GetBytes("q 200 0 0 150 72 600 cm /Im0 Do Q"))));
            writer.Finish();
        }

        return output.ToArray();
    }

    // A P4 PBM, its bits past the width cleared: jbig2dec sets them on a page whose default pixel is black.
    private static (int Width, int Height, byte[][] Rows) ReadPbm(string path)
    {
        var raw = File.ReadAllBytes(path);
        var at = 0;
        var fields = new List<string>();
        while (fields.Count < 3)
        {
            while (char.IsWhiteSpace((char)raw[at]))
                at++;
            var start = at;
            while (!char.IsWhiteSpace((char)raw[at]))
                at++;
            fields.Add(Encoding.ASCII.GetString(raw, start, at - start));
        }

        Assert.Equal("P4", fields[0]);
        int width = int.Parse(fields[1]), height = int.Parse(fields[2]), stride = (width + 7) / 8;
        at++;
        var padding = (byte)(0xFF << ((8 - width % 8) % 8));
        var rows = new byte[height][];
        for (var y = 0; y < height; y++)
        {
            rows[y] = raw.AsSpan(at + y * stride, stride).ToArray();
            rows[y][^1] &= padding;
        }

        return (width, height, rows);
    }
}
