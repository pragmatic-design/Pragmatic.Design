using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Extraction;

/// <summary>
///     Files built to make extraction cost far more than they weigh: a content stream named over and over, forms that draw
///     forms many times each, a CIDFont whose widths name every CID many times. Each is refused with a typed error naming a
///     limit, or read within it; none hangs or runs out of memory.
/// </summary>
public class HostileExtractionTests
{
    [Fact]
    public void A_content_stream_named_over_and_over_goes_past_the_decoded_length_limit()
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var font = writer.File.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Helvetica"));
            var stream = writer.File.WriteStream(new PdfDictionary(), Encoding.ASCII.GetBytes("BT /F1 12 Tf 72 700 Td (" + new string('x', 1000) + ") Tj ET"));
            var contents = new PdfArray();
            for (var i = 0; i < 5000; i++)
                contents.Add(stream);
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", font))).Set("Contents", contents));
            writer.Finish();
        }

        var limited = Opened(output.ToArray(), new PdfReadLimits { MaxDecodedLength = 1024 * 1024 });
        var text = limited.ExtractText();
        Assert.True(text.IsFailure);
        Assert.Equal((PdfReadLimit.DecodedLength, "PDF_LIMIT_EXCEEDED"), (text.Error.Limit, text.Error.Code));

        // Within a larger limit the same file reads, the stream once per time it is named.
        var read = Ok(Opened(output.ToArray(), PdfReadLimits.Default).ExtractText());
        Assert.Equal(5000 * 1000, read.Count(c => c == 'x'));
    }

    [Fact]
    public void Forms_that_draw_forms_many_times_each_stop_at_a_limit()
    {
        // Ten levels of forms, each drawing the next ten times: 10^9 draws of the last, which shows a word.
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var font = writer.File.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", "Helvetica"));
            var fonts = new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", font));
            var next = writer.File.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form").Set("BBox", PdfArray.OfNumbers(0, 0, 10, 10)).Set("Resources", fonts),
                "BT /F1 12 Tf (word) Tj ET"u8);
            for (var level = 0; level < 9; level++)
            {
                var draws = string.Concat(Enumerable.Repeat("/X Do ", 10));
                next = writer.File.WriteStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form").Set("BBox", PdfArray.OfNumbers(0, 0, 10, 10))
                    .Set("Resources", new PdfDictionary().Set("XObject", new PdfDictionary().Set("X", next))), Encoding.ASCII.GetBytes(draws));
            }

            var page = writer.File.WriteStream(new PdfDictionary(), "/X Do"u8);
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("XObject", new PdfDictionary().Set("X", next))).Set("Contents", page));
            writer.Finish();
        }

        var text = Opened(output.ToArray(), new PdfReadLimits { Timeout = TimeSpan.FromSeconds(3) }).ExtractText();
        Assert.True(text.IsFailure, "a billion draws were read");
        Assert.True(text.Error.Limit is PdfReadLimit.DecodedLength or PdfReadLimit.Time, text.Error.Reason);
    }

    [Fact]
    public void Widths_that_name_every_cid_many_times_cost_what_they_weigh()
    {
        // 200 ranges of 65,536 CIDs each, none shared: expanded per CID that is 13 million entries, hundreds of megabytes;
        // kept as ranges it is 200.
        var w = new PdfArray();
        for (var i = 0; i < 200; i++)
            w.Add(i * 65536).Add(i * 65536 + 65535).Add(500);
        var pdf = TextExtractionTests.OnePage(file =>
        {
            var cidFont = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "CIDFontType2").Set("BaseFont", "Wide")
                .Set("CIDSystemInfo", new PdfDictionary().SetText("Registry", "Adobe").SetText("Ordering", "Identity").Set("Supplement", 0)).Set("W", w));
            var font = file.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type0").Set("BaseFont", "Wide").Set("Encoding", "Identity-H")
                .Set("DescendantFonts", new PdfArray().Add(cidFont))
                .Set("ToUnicode", file.WriteStream(new PdfDictionary(), "begincmap 1 begincodespacerange <0000> <FFFF> endcodespacerange 1 beginbfchar <0041> <0041> endbfchar endcmap"u8)));
            return (new PdfDictionary().Set("F1", font), "BT /F1 12 Tf 72 700 Td <00410041> Tj ET");
        });

        var document = Opened(pdf, PdfReadLimits.Default);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal("AA", Ok(document.ExtractText()));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated < 32 * 1024 * 1024, $"{allocated:N0} bytes allocated to read two characters");
    }

    private static PdfDocument Opened(byte[] data, PdfReadLimits limits)
    {
        var opened = PdfDocument.Open(data, new PdfOpenOptions { Limits = limits });
        Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Reason : null);
        return opened.Value;
    }
}
