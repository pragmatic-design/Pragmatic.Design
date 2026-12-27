using System.Text;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Extraction;

/// <summary>
///     CCITTFaxDecode images: the streams libtiff coded (Group 3 one- and two-dimensional, Group 4) come out of the file as
///     the samples libtiff coded, in PDF's sense of 0 for black unless BlackIs1, and PdfPig, which decodes CCITT on its
///     own, reads the same samples. Damaged and hostile data ends within the file's limits.
/// </summary>
public class CcittImageTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Ccitt");

    public static TheoryData<string> Streams() => [.. Directory.EnumerateFiles(Files, "*.fax").Select(p => Path.GetFileNameWithoutExtension(p)).Order()];

    [Theory]
    [MemberData(nameof(Streams))]
    public void A_fax_image_comes_out_as_the_samples_it_codes(string name)
    {
        var (width, height, k) = Describe(name);
        var bits = File.ReadAllBytes(Path.Combine(Files, name + ".bits"));
        var pdf = Pdf(File.ReadAllBytes(Path.Combine(Files, name + ".fax")), width, height, Parameters(width, height, k));

        var image = Assert.Single(Ok(Open(pdf).ExtractImages()));

        Assert.Null(image.Filter);
        Assert.Equal(Inverted(bits), image.Data.ToArray()); // 0 is black in a PDF image by default

        using var pig = UglyToad.PdfPig.PdfDocument.Open(pdf);
        var theirs = Assert.Single(pig.GetPage(1).GetImages());
        Assert.True(theirs.TryGetBytesAsMemory(out var decoded), "PdfPig decodes the stream");
        Assert.Equal(image.Data.ToArray(), decoded.ToArray());
    }

    [Fact]
    public void BlackIs1_keeps_the_samples_as_coded()
    {
        const string name = "coffee-g4-203x151";
        var (width, height, k) = Describe(name);
        var bits = File.ReadAllBytes(Path.Combine(Files, name + ".bits"));
        var parameters = Parameters(width, height, k).Set("BlackIs1", PdfBoolean.True);

        var image = Assert.Single(Ok(Open(Pdf(File.ReadAllBytes(Path.Combine(Files, name + ".fax")), width, height, parameters)).ExtractImages()));

        Assert.Equal(bits, image.Data.ToArray());
    }

    [Fact]
    public void The_png_of_a_fax_image_is_its_samples_black_on_white()
    {
        const string name = "coffee-g4-203x151";
        var (width, height, k) = Describe(name);
        var bits = File.ReadAllBytes(Path.Combine(Files, name + ".bits"));
        var stride = (width + 7) / 8;

        var image = Assert.Single(Ok(Open(Pdf(File.ReadAllBytes(Path.Combine(Files, name + ".fax")), width, height, Parameters(width, height, k))).ExtractImages()));
        var converted = image.ToPng();
        Assert.True(converted.IsSuccess, converted.IsFailure ? converted.Error.Reason : null);
        using var png = PngDecoder.Decode(converted.Value);

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var black = (bits[y * stride + x / 8] >> (7 - x % 8) & 1) == 1;
                Assert.Equal(black ? 0 : 255, png.Pixels[(y * width + x) * 4]);
            }
        }
    }

    [Fact]
    public void Rows_stops_the_image_where_the_parameters_say()
    {
        const string name = "stripes-g3-2d-1800x61";
        var (width, _, k) = Describe(name);
        var bits = File.ReadAllBytes(Path.Combine(Files, name + ".bits"));
        var stride = (width + 7) / 8;

        var image = Assert.Single(Ok(Open(Pdf(File.ReadAllBytes(Path.Combine(Files, name + ".fax")), width, 10, Parameters(width, 10, k))).ExtractImages()));

        Assert.Equal(Inverted(bits[..(10 * stride)]), image.Data.ToArray());
    }

    [Fact]
    public void A_truncated_stream_keeps_the_lines_that_decoded()
    {
        const string name = "coffee-g4-203x151";
        var (width, height, k) = Describe(name);
        var fax = File.ReadAllBytes(Path.Combine(Files, name + ".fax"));
        var bits = File.ReadAllBytes(Path.Combine(Files, name + ".bits"));
        var stride = (width + 7) / 8;

        var image = Assert.Single(Ok(Open(Pdf(fax[..(fax.Length / 2)], width, height, Parameters(width, height, k))).ExtractImages()));

        var lines = image.Data.Length / stride;
        Assert.InRange(lines, 1, height - 1);
        Assert.Equal(0, image.Data.Length % stride);
        // Every line but the last one read may be cut short of its end: the ones before it are those libtiff coded.
        Assert.Equal(Inverted(bits[..((lines - 1) * stride)]), image.Data[..((lines - 1) * stride)].ToArray());
    }

    [Fact]
    public void Columns_past_the_decoded_length_limit_are_refused_before_a_line_is_allocated()
    {
        // A line of two billion pixels is 256 MB, past a 1 MB limit: refused before the decoder allocates the line.
        var pdf = Pdf([0b1000_0000], int.MaxValue, 1, new PdfDictionary().Set("K", -1).Set("Columns", int.MaxValue));
        var document = PdfDocument.Open(pdf, new PdfOpenOptions { Limits = new PdfReadLimits { MaxDecodedLength = 1024 * 1024 } }).Value;
        var before = GC.GetAllocatedBytesForCurrentThread();

        var failed = document.ExtractImages();

        Assert.True(failed.IsFailure);
        Assert.Equal("PDF_LIMIT_EXCEEDED", failed.Error.Code);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 16 * 1024 * 1024);
    }

    [Fact]
    public void A_stream_of_tiny_lines_stops_at_the_decoded_length_limit()
    {
        // Every bit a Group 4 line all white (vertical 0, one bit): 4 KB of ones is 32,768 lines of 1,250 bytes, 40 MB
        // from 4 KB. Without /Rows nothing but the limit stops it.
        var ones = new byte[4096];
        Array.Fill(ones, (byte)0xFF);
        var pdf = Pdf(ones, 10000, 1, new PdfDictionary().Set("K", -1).Set("Columns", 10000));
        var document = PdfDocument.Open(pdf, new PdfOpenOptions { Limits = new PdfReadLimits { MaxDecodedLength = 1024 * 1024 } }).Value;

        var failed = document.ExtractImages();

        Assert.True(failed.IsFailure);
        Assert.Equal("PDF_LIMIT_EXCEEDED", failed.Error.Code);
    }

    [Fact]
    public async Task Mutated_fax_data_and_parameters_decode_or_fail_typed_and_never_hang()
    {
        var names = Directory.EnumerateFiles(Files, "*.fax").Select(p => Path.GetFileNameWithoutExtension(p)).Order().ToArray();
        var random = new Random(20261227);
        var decoded = 0;
        for (var round = 0; round < 400; round++)
        {
            var name = names[round % names.Length];
            var (width, height, k) = Describe(name);
            var fax = File.ReadAllBytes(Path.Combine(Files, name + ".fax"));
            switch (round % 4)
            {
                case 0: // flip bytes
                    for (var n = 0; n < 1 + round % 20; n++)
                        fax[random.Next(fax.Length)] = (byte)random.Next(256);
                    break;
                case 1: // truncate
                    fax = fax[..random.Next(0, fax.Length)];
                    break;
                case 2: // another coding than the one the data has
                    k = random.Next(-2, 3);
                    break;
                default: // another width, the rows left open
                    width = random.Next(-5, 40000);
                    height = 0;
                    break;
            }

            var pdf = Pdf(fax, Math.Max(width, 1), Math.Max(height, 1), new PdfDictionary().Set("K", k).Set("Columns", width).Set("Rows", height));
            var task = Task.Run(() =>
            {
                var images = Open(pdf).ExtractImages();
                if (images.IsFailure)
                    return false;
                foreach (var image in images.Value)
                    _ = image.ToPng();
                return true;
            });
            var finished = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5)));
            Assert.True(ReferenceEquals(finished, task), $"round {round} ({name}) hung");
            if (await task)
                decoded++;
        }

        Assert.True(decoded > 0, "no mutated image decoded at all");
    }

    internal static (int Width, int Height, int K) Describe(string name)
    {
        var size = name[(name.LastIndexOf('-') + 1)..].Split('x');
        var k = name.Contains("-g4-", StringComparison.Ordinal) ? -1 : name.Contains("-2d", StringComparison.Ordinal) ? 1 : 0;
        return (int.Parse(size[0]), int.Parse(size[1]), k);
    }

    internal static PdfDictionary Parameters(int width, int height, int k) => new PdfDictionary().Set("K", k).Set("Columns", width).Set("Rows", height);

    internal static byte[] Inverted(byte[] bits) => [.. bits.Select(b => (byte)~b)];

    internal static byte[] Pdf(byte[] fax, int width, int height, PdfDictionary parameters)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var dictionary = new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image").Set("Width", width).Set("Height", height)
                .Set("ColorSpace", "DeviceGray").Set("BitsPerComponent", 1).Set("Filter", "CCITTFaxDecode").Set("DecodeParms", parameters);
            var image = writer.File.WriteStream(dictionary, fax, PdfCompression.None); // the fax data as it is, under its own filter
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("XObject", new PdfDictionary().Set("Im0", image)))
                .Set("Contents", writer.File.WriteStream(new PdfDictionary(), Encoding.ASCII.GetBytes("q 200 0 0 150 72 600 cm /Im0 Do Q"))));
            writer.Finish();
        }

        return output.ToArray();
    }
}
