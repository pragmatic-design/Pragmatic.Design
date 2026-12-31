using Pragmatic.Pdf.Graphics;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using Pragmatic.Pdf.Tests.Graphics;
using Pragmatic.Result;

namespace Pragmatic.Pdf.Tests.Editing;

/// <summary>Files for the editing tests, written through the object writer: pages that say which they are.</summary>
internal static class EditFiles
{
    /// <summary>
    ///     An A4 document of <paramref name="pages" /> pages, page n saying "Sheet n of" and the prefix, 72 points in and down;
    ///     with <paramref name="xmp" />, an uncompressed XMP stream in the catalog.
    /// </summary>
    public static byte[] Sheets(int pages, string prefix = "A", byte[]? xmp = null)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var font = new EmbeddedFont(PackagedFonts.Regular, "F1", writer.File.Allocate());
            var resources = writer.File.Write(new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", font.Reference)));
            for (var n = 1; n <= pages; n++)
            {
                using var content = new ContentStreamBuilder();
                content.BeginText();
                content.SetFont("F1", 12);
                content.SetTextPosition(72, 770);
                var text = $"Sheet {n} of {prefix}";
                var glyphs = new ushort[text.Length];
                for (var i = 0; i < text.Length; i++)
                    glyphs[i] = font.Use(font.Font.GlyphId(text[i]), text[i]);
                content.ShowGlyphs(glyphs);
                content.EndText();
                writer.AddPage(new PdfDictionary()
                    .Set("MediaBox", PdfArray.OfNumbers(0, 0, 595, 842))
                    .Set("Contents", writer.File.WriteStream(new PdfDictionary(), content.Written))
                    .Set("Resources", resources));
            }

            font.Write(writer.File);
            if (xmp is not null)
                writer.Catalog.Set("Metadata", writer.File.WriteStream(new PdfDictionary().Set("Type", "Metadata").Set("Subtype", "XML"), xmp, PdfCompression.None));
            writer.Finish(new PdfDictionary().SetText("Title", prefix + " sheets"));
        }

        return output.ToArray();
    }

    /// <summary>
    ///     Four pages "Sheet 1 of N" to "Sheet 4 of N" under two intermediate nodes of the page tree. The pages hold only their
    ///     content: the root gives every page its font and a 300 × 400 media box, the first node turns its pages 90°, the
    ///     second gives its pages a 500 × 500 media box.
    /// </summary>
    public static byte[] NestedSheets()
    {
        using var output = new MemoryStream();
        using (var file = new PdfFileWriter(output))
        {
            var font = new EmbeddedFont(PackagedFonts.Regular, "F1", file.Allocate());
            var root = file.Allocate();
            var nodes = new[] { file.Allocate(), file.Allocate() };
            var pages = new PdfReference[4];
            for (var n = 1; n <= 4; n++)
            {
                using var content = new ContentStreamBuilder();
                content.BeginText();
                content.SetFont("F1", 12);
                content.SetTextPosition(20, 200);
                var text = $"Sheet {n} of N";
                var glyphs = new ushort[text.Length];
                for (var i = 0; i < text.Length; i++)
                    glyphs[i] = font.Use(font.Font.GlyphId(text[i]), text[i]);
                content.ShowGlyphs(glyphs);
                content.EndText();
                pages[n - 1] = file.Write(new PdfDictionary()
                    .Set("Type", "Page")
                    .Set("Parent", nodes[(n - 1) / 2])
                    .Set("Contents", file.WriteStream(new PdfDictionary(), content.Written)));
            }

            file.Write(nodes[0], new PdfDictionary().Set("Type", "Pages").Set("Parent", root).Set("Rotate", 90)
                .Set("Kids", new PdfArray().Add(pages[0]).Add(pages[1])).Set("Count", 2));
            file.Write(nodes[1], new PdfDictionary().Set("Type", "Pages").Set("Parent", root).Set("MediaBox", PdfArray.OfNumbers(0, 0, 500, 500))
                .Set("Kids", new PdfArray().Add(pages[2]).Add(pages[3])).Set("Count", 2));
            file.Write(root, new PdfDictionary().Set("Type", "Pages").Set("MediaBox", PdfArray.OfNumbers(0, 0, 300, 400))
                .Set("Resources", new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", font.Reference)))
                .Set("Kids", new PdfArray().Add(nodes[0]).Add(nodes[1])).Set("Count", 4));
            font.Write(file);
            file.Finish(file.Write(new PdfDictionary().Set("Type", "Catalog").Set("Pages", root)), null);
        }

        return output.ToArray();
    }

    /// <summary>The document a test edits: opened, or the test fails with the reason.</summary>
    public static PdfDocument Open(byte[] data, string? password = null)
    {
        var opened = PdfDocument.Open(data, new PdfOpenOptions { Password = password });
        Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Reason : null);
        return opened.Value;
    }

    /// <summary>The value an operation returned, or the test fails with the reason.</summary>
    public static T Ok<T>(Result<T, PdfReadError> result)
    {
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Reason : null);
        return result.Value;
    }

    /// <summary>An edit that succeeded, or the test fails with the reason.</summary>
    public static void Ok(VoidResult<PdfReadError> result) => Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Reason : null);

    /// <summary>Each page's text as PdfPig reads it, trimmed.</summary>
    public static string[] PageTexts(byte[] pdf)
    {
        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        return [.. document.GetPages().Select(p => p.Text.Trim())];
    }
}
