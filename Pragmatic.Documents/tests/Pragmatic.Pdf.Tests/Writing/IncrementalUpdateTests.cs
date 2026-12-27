using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Tests.Reading;
using Pragmatic.Pdf.Writing;
using UglyToad.PdfPig;

namespace Pragmatic.Pdf.Tests.Writing;

/// <summary>
///     An update appended to a file: the original bytes stay, the new objects and the changed ones are
///     found through the new section, by this reader and by PdfPig, on files ending with a table and
///     with a cross-reference stream, and on a file already updated once.
/// </summary>
public class IncrementalUpdateTests
{
    [Theory]
    [InlineData("sample-managed.pdf", false)]
    [InlineData("typst-1000.pdf", true)]
    [InlineData("sample-incremental.pdf", false)]
    [InlineData("sample-objstm.pdf", true)]
    public void An_update_keeps_the_original_bytes_and_adds_what_changed(string name, bool xrefStream)
    {
        var original = ReaderTests.Bytes(name);
        var source = PdfDocumentReader.Open(original);
        Assert.Equal(xrefStream, source.CrossReference.UsesXrefStream);
        var pages = source.PageCount;

        var update = new PdfIncrementalUpdate(source);
        // The information dictionary, replaced with a new subject.
        var info = new PdfDictionary();
        if (source.Info is { } existing)
        {
            foreach (var (key, value) in existing.Entries)
                info.Set(key.Value, value);
        }

        info.SetText("Subject", "Updated in place");
        update.Trailer.Set("Info", update.Add(info));

        // A square annotation on the first page: the page object is rewritten with an /Annots entry.
        var page = source.Pages[0];
        var annotation = update.Add(new PdfDictionary()
            .Set("Type", "Annot").Set("Subtype", "Square")
            .Set("Rect", PdfArray.OfNumbers(100, 100, 200, 200))
            .Set("C", PdfArray.OfNumbers(1, 0, 0)));
        var pageDictionary = new PdfDictionary();
        foreach (var (key, value) in page.Dictionary.Entries)
            pageDictionary.Set(key.Value, value);
        var annots = source.Get<PdfArray>(page.Dictionary, "Annots") is { } existingAnnots ? existingAnnots : new PdfArray();
        annots.Add(annotation);
        pageDictionary.Set("Annots", annots);
        update.Set(page.Reference, pageDictionary);

        // A new stream object too, Flate-compressed on the way out.
        var note = update.AddStream(new PdfDictionary().Set("Type", "EmbeddedFile"), Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("payload ", 100))));

        var updated = update.ToArray();
        Assert.True(updated.AsSpan(0, original.Length).SequenceEqual(original), "the original bytes changed");

        var reader = PdfDocumentReader.Open(updated);
        Assert.False(reader.WasRepaired, "the update's cross-reference section was not followed");
        Assert.Equal(xrefStream, reader.CrossReference.UsesXrefStream);
        Assert.Equal(pages, reader.PageCount);
        Assert.Equal("Updated in place", Encoding.ASCII.GetString(reader.Get<PdfString>(reader.Info, "Subject")!.Bytes.Span));
        var newAnnots = reader.Get<PdfArray>(reader.Pages[0].Dictionary, "Annots");
        Assert.NotNull(newAnnots);
        Assert.Equal("Square", reader.Get<PdfName>(reader.Resolve(newAnnots[newAnnots.Count - 1]) as PdfDictionary, "Subtype")?.Value);
        var stream = Assert.IsType<PdfStream>(reader.GetObject(note));
        Assert.Equal("FlateDecode", ((PdfName)stream["Filter"]!).Value);
        Assert.StartsWith("payload payload", Encoding.ASCII.GetString(stream.Decode().Span), StringComparison.Ordinal);

        using var pig = UglyToad.PdfPig.PdfDocument.Open(updated);
        Assert.Equal(pages, pig.NumberOfPages);
        Assert.Equal("Updated in place", pig.Information.Subject);
        Assert.Contains(pig.GetPage(1).GetAnnotations(), a => a.Type == UglyToad.PdfPig.Annotations.AnnotationType.Square);
    }

    [Fact]
    public void A_repaired_file_is_refused_with_the_reason()
    {
        var repaired = Assert.Throws<PdfReadException>(() => new PdfIncrementalUpdate(PdfDocumentReader.Open(ReaderTests.Bytes("sample-shifted.pdf"))));
        Assert.Contains("rebuilt", repaired.Message, StringComparison.Ordinal);
    }
}
