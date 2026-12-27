using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;
using UglyToad.PdfPig;

namespace Pragmatic.Pdf.Tests.Writing;

/// <summary>
///     Pages copied out of read documents into a new file keep what they show: an independent reader finds the same pages
///     with the same text, whatever structure the source had, and a stream embedded twice can be written once.
/// </summary>
public class ObjectCopierTests
{
    private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    [Theory]
    [InlineData("sample-managed.pdf")]
    [InlineData("sample-objstm.pdf")]
    [InlineData("sample-aes-256.pdf")]
    [InlineData("typst-1000.pdf")]
    public void Every_page_copied_shows_the_text_it_showed_in_the_source(string name)
    {
        var source = Fixture(name);
        var copy = CopyPages(false, PdfDocumentReader.Open(source));

        using var original = UglyToad.PdfPig.PdfDocument.Open(source);
        using var copied = UglyToad.PdfPig.PdfDocument.Open(copy, new ParsingOptions { UseLenientParsing = false });
        Assert.Equal(original.NumberOfPages, copied.NumberOfPages);
        for (var page = 1; page <= original.NumberOfPages; page++)
            Assert.Equal(original.GetPage(page).Text, copied.GetPage(page).Text);
    }

    [Fact]
    public void Pages_of_two_documents_join_in_order()
    {
        var first = PdfDocumentReader.Open(Fixture("sample-managed.pdf"));
        var second = PdfDocumentReader.Open(Fixture("invoice-qr.pdf"));
        var copy = CopyPages(false, first, second);

        using var document = UglyToad.PdfPig.PdfDocument.Open(copy);
        Assert.Equal(first.PageCount + second.PageCount, document.NumberOfPages);
        using var invoice = UglyToad.PdfPig.PdfDocument.Open(Fixture("invoice-qr.pdf"));
        Assert.Equal(invoice.GetPage(1).Text, document.GetPage(first.PageCount + 1).Text);
    }

    [Fact]
    public void A_stream_embedded_twice_is_written_once_when_asked()
    {
        var source = Fixture("sample-managed.pdf");
        var plain = CopyPages(false, PdfDocumentReader.Open(source), PdfDocumentReader.Open(source));
        var deduplicated = CopyPages(true, PdfDocumentReader.Open(source), PdfDocumentReader.Open(source));

        // The second copy's fonts and images point at the first copy's: the file is well under twice the source.
        Assert.True(deduplicated.Length < plain.Length * 3 / 4, $"{deduplicated.Length} B deduplicated against {plain.Length} B");
        using var document = UglyToad.PdfPig.PdfDocument.Open(deduplicated);
        Assert.Equal(document.GetPage(1).Text, document.GetPage(5).Text);
    }

    [Fact]
    public void A_stream_whose_dictionary_points_back_at_it_is_copied_once_without_looping()
    {
        using var source = new MemoryStream();
        using (var writer = new PdfDocumentWriter(source))
        {
            var content = writer.File.Allocate();
            var operators = System.Text.Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("72 72 100 50 re S\n", 40)));
            writer.File.WriteStream(content, new PdfDictionary().Set("Self", content), operators, PdfCompression.None);
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 595.276, 841.89)).Set("Contents", content));
            writer.Finish();
        }

        var copy = CopyPages(true, PdfDocumentReader.Open(source.ToArray()));

        var reader = PdfDocumentReader.Open(copy);
        Assert.False(reader.WasRepaired);
        var stream = Assert.IsType<PdfStream>(reader.Resolve(reader.Pages[0].Dictionary["Contents"]));
        Assert.Equal(reader.Pages[0].Dictionary["Contents"] is PdfIndirect indirect ? indirect.Reference : default, ((PdfIndirect)stream["Self"]!).Reference);
    }

    private static byte[] CopyPages(bool deduplicate, params PdfDocumentReader[] sources)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var copier = new PdfObjectCopier(writer.File) { DeduplicateStreams = deduplicate };
            var pages = new List<(PdfDocumentReader Source, PdfPage Page, PdfReference Target)>();
            foreach (var source in sources)
            {
                foreach (var page in source.Pages)
                {
                    var target = writer.File.Allocate();
                    copier.MapExternally(source, page.Reference, target);
                    pages.Add((source, page, target));
                }
            }

            foreach (var (source, page, target) in pages)
            {
                var dictionary = new PdfDictionary();
                foreach (var (key, value) in page.Flattened().Entries)
                {
                    // The parent is the new tree's, and annotations would reach back into the source's structure.
                    if (key.Value is not ("Parent" or "Annots"))
                        dictionary.Set(key.Value, copier.Copy(source, value));
                }

                writer.AddPage(target, dictionary);
            }

            copier.Flush();
            writer.Finish();
        }

        return output.ToArray();
    }
}
