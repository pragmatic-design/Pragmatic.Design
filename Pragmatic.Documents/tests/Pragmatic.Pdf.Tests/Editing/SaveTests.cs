using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Pages;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Tests.Reading;
using Pragmatic.Pdf.Writing;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;

namespace Pragmatic.Pdf.Tests.Editing;

/// <summary>
///     Saving by rewriting: updates collapsed and what nothing reaches left out, uncompressed streams compressed, identical
///     streams written once, metadata stripped on request, and the text PdfPig reads unchanged through all of it.
/// </summary>
public class SaveTests
{
    [Fact]
    public void An_updated_file_collapses_to_what_it_uses_with_the_same_text()
    {
        var original = ReaderTests.Bytes("sample-incremental.pdf");
        Assert.NotNull(PdfDocumentReader.Open(original).Trailer["Prev"]);
        var rewritten = Ok(Open(original).Save());

        Assert.True(rewritten.Length < original.Length, $"{rewritten.Length} vs {original.Length}");
        Assert.Null(PdfDocumentReader.Open(rewritten).Trailer["Prev"]);
        Assert.Equal(PageTexts(original), PageTexts(rewritten));
    }

    [Fact]
    public void What_an_edit_removed_is_gone_from_the_rewritten_file()
    {
        var document = Open(Sheets(2));
        Ok(document.AddAnnotations([new PdfAnnotation { Page = 2, Bounds = new PdfRectangle(72, 700, 92, 720), Contents = "Remove me" }]));
        var annotated = Ok(document.SaveIncremental());
        Assert.True(HoldsText(annotated, "Remove me"));

        var reopened = Open(annotated);
        Assert.Equal(1, Ok(reopened.RemoveAnnotations(_ => true)));
        Assert.True(HoldsText(Ok(reopened.SaveIncremental()), "Remove me")); // unreferenced, still in the file
        Assert.False(HoldsText(Ok(reopened.Save()), "Remove me"));
    }

    /// <summary>Whether any object of the file is a dictionary holding <paramref name="text" /> as a text string.</summary>
    private static bool HoldsText(byte[] pdf, string text)
    {
        var reader = PdfDocumentReader.Open(pdf);
        for (var n = 1; n <= reader.HighestObjectNumber; n++)
        {
            if (reader.GetObject(new PdfReference(n)) is not PdfDictionary dictionary)
                continue;
            foreach (var (_, value) in dictionary.Entries)
            {
                if (value is PdfString s && PdfTextString.Decode(s.Bytes.Span) == text)
                    return true;
            }
        }

        return false;
    }

    [Fact]
    public void Uncompressed_streams_are_compressed_unless_asked_not_to()
    {
        var plain = TestFilesWithContent(string.Concat(Enumerable.Repeat("0 0 m 595 842 l S\n", 2000)));
        var compressed = Ok(Open(plain).Save());
        var kept = Ok(Open(plain).Save(new PdfSaveOptions { RecompressStreams = false }));
        Assert.True(compressed.Length < plain.Length / 10, $"{compressed.Length} vs {plain.Length}");
        Assert.True(kept.Length > plain.Length * 9 / 10, $"{kept.Length} vs {plain.Length}");
    }

    [Fact]
    public void Identical_streams_are_written_once_unless_asked_not_to()
    {
        // A page with a JPEG stamped on it, merged with itself: the photo twice in the merged file.
        var jpeg = ReaderTests.Bytes("big.jpg");
        var page = Open(Sheets(1));
        Ok(page.Stamp([new PdfStamp { Image = jpeg, ImageWidth = 100 }]));
        var single = Ok(page.Save());
        using var merged = new MemoryStream();
        PdfPageAssembly.MergeTo(merged, [single, single]);

        var once = Ok(Open(merged.ToArray()).Save());
        var twice = Ok(Open(merged.ToArray()).Save(new PdfSaveOptions { DeduplicateStreams = false }));
        Assert.True(once.Length < twice.Length - jpeg.Length / 2, $"once {once.Length}, twice {twice.Length}, photo {jpeg.Length}");
        using var pig = UglyToad.PdfPig.PdfDocument.Open(once);
        Assert.All(pig.GetPages(), p => Assert.Equal(jpeg, Assert.Single(p.GetImages()).RawBytes.ToArray()));
    }

    [Fact]
    public void Metadata_is_kept_and_stripped_on_request()
    {
        var titled = Sheets(1, "Secret");
        Assert.Equal("Secret sheets", Open(Ok(Open(titled).Save())).Metadata.Title);

        var stripped = Ok(Open(titled).Save(new PdfSaveOptions { StripMetadata = true }));
        var reader = PdfDocumentReader.Open(stripped);
        Assert.Null(reader.Info);
        Assert.Null(reader.Catalog["Metadata"]);
        Assert.True(HoldsText(titled, "Secret sheets"));
        Assert.False(HoldsText(stripped, "Secret sheets"));
        Assert.Equal(["Sheet 1 of Secret"], PageTexts(stripped));
    }

    /// <summary>One page whose content stream is <paramref name="content" />, written uncompressed.</summary>
    private static byte[] TestFilesWithContent(string content)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var stream = writer.File.WriteStream(new PdfDictionary(), Encoding.ASCII.GetBytes(content), PdfCompression.None);
            writer.AddPage(new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 595, 842)).Set("Contents", stream));
            writer.Finish();
        }

        return output.ToArray();
    }
}
