using System.Text;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using Pragmatic.Result;

namespace Pragmatic.Pdf.Tests.Redaction;

/// <summary>Files to redact: pages written object by object, so each test says exactly what its content draws.</summary>
internal static class RedactionFiles
{
    /// <summary>A file whose pages <paramref name="build" /> adds, with the writer to add their objects to.</summary>
    public static byte[] Build(Action<PdfDocumentWriter> build, PdfDictionary? info = null)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            build(writer);
            writer.Finish(info);
        }

        return output.ToArray();
    }

    /// <summary>A US Letter page drawing <paramref name="content" />, uncompressed, with <paramref name="resources" />.</summary>
    public static PdfReference Page(PdfDocumentWriter writer, PdfDictionary resources, string content, int rotate = 0, PdfArray? annots = null)
    {
        var contents = writer.File.WriteStream(new PdfDictionary(), Encoding.Latin1.GetBytes(content), PdfCompression.None);
        var page = new PdfDictionary()
            .Set("MediaBox", PdfArray.OfNumbers(0, 0, 612, 792))
            .Set("Resources", resources)
            .Set("Contents", contents);
        if (annots is not null)
            page.Set("Annots", annots);
        if (rotate != 0)
            page.Set("Rotate", rotate);
        return writer.AddPage(page);
    }

    /// <summary>A standard 14 font, written as an object of its own, in WinAnsi.</summary>
    public static PdfReference Font(PdfDocumentWriter writer, string baseFont = "Helvetica")
        => writer.File.Write(new PdfDictionary().Set("Type", "Font").Set("Subtype", "Type1").Set("BaseFont", baseFont).Set("Encoding", "WinAnsiEncoding"));

    /// <summary>Resources holding Helvetica as <c>/F1</c>.</summary>
    public static PdfDictionary Fonts(PdfDocumentWriter writer) => new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", Font(writer)));

    /// <summary>A <paramref name="width" /> by <paramref name="height" /> RGB image, each pixel <paramref name="colour" /> gives, raw or as a JPEG.</summary>
    public static PdfReference Image(PdfDocumentWriter writer, int width, int height, Func<int, int, (byte R, byte G, byte B)> colour, bool jpeg)
    {
        var dictionary = new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image")
            .Set("Width", width).Set("Height", height).Set("ColorSpace", "DeviceRGB").Set("BitsPerComponent", 8);
        if (!jpeg)
        {
            var samples = new byte[width * height * 3];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var (r, g, b) = colour(x, y);
                    var at = (y * width + x) * 3;
                    (samples[at], samples[at + 1], samples[at + 2]) = (r, g, b);
                }
            }

            return writer.File.WriteStream(dictionary, samples);
        }

        var pixels = new PixelBuffer(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (r, g, b) = colour(x, y);
                var at = (y * width + x) * 4;
                (pixels.Pixels[at], pixels.Pixels[at + 1], pixels.Pixels[at + 2], pixels.Pixels[at + 3]) = (r, g, b, 255);
            }
        }

        using var encoded = new MemoryStream();
        JpegEncoder.Write(pixels, encoded, 95);
        pixels.Dispose();
        return writer.File.WriteStream(dictionary.Set("Filter", "DCTDecode"), encoded.ToArray(), PdfCompression.None);
    }

    /// <summary>A form XObject drawing <paramref name="content" /> with Helvetica as <c>/F1</c>.</summary>
    public static PdfReference Form(PdfDocumentWriter writer, PdfReference font, string content)
        => writer.File.WriteStream(
            new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form")
                .Set("BBox", PdfArray.OfNumbers(0, 0, 612, 792))
                .Set("Resources", new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", font))),
            Encoding.Latin1.GetBytes(content), PdfCompression.None);

    public static PdfDocument Open(byte[] data)
    {
        var opened = PdfDocument.Open(data);
        Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.ToString() : null);
        return opened.Value;
    }

    public static T Ok<T>(Result<T, PdfReadError> result)
    {
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Reason : null);
        return result.Value;
    }

    public static void Ok(VoidResult<PdfReadError> result) => Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Reason : null);

    public static PdfRedactionReport Applied(Result<PdfRedactionReport, PdfRedactionError> result)
    {
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Reason + "\n" + string.Join("\n", result.Error.Leftovers) : null);
        return result.Value;
    }

    /// <summary>Marks <paramref name="areas" /> and applies them, the report returned.</summary>
    public static PdfRedactionReport Redact(PdfDocument document, params PdfRedactionArea[] areas)
    {
        Ok(document.MarkRedactions(areas));
        return Applied(document.ApplyRedactions());
    }

    /// <summary>
    ///     Every string of every object the file holds, and every stream decoded, as Latin-1: where a value would survive if
    ///     anything kept it, whether or not a page draws it.
    /// </summary>
    public static string AllText(byte[] pdf)
    {
        var reader = Pdf.Reading.PdfDocumentReader.Open(pdf);
        var text = new StringBuilder();
        for (var n = 1; n <= reader.HighestObjectNumber; n++)
            Collect(reader.Resolve(new PdfIndirect(new PdfReference(n))), text, 0);
        return text.ToString();
    }

    private static void Collect(PdfObject? value, StringBuilder text, int depth)
    {
        if (depth > 32)
            return;
        switch (value)
        {
            case PdfString s:
                text.Append(Encoding.Latin1.GetString(s.Bytes.Span)).Append('\n');
                break;
            case PdfArray array:
                for (var i = 0; i < array.Count; i++)
                    Collect(array[i], text, depth + 1);
                break;
            case Pdf.Reading.PdfStream stream:
                text.Append(Encoding.Latin1.GetString(stream.Decode().Span)).Append('\n');
                foreach (var (_, entry) in stream.Entries)
                    Collect(entry, text, depth + 1);
                break;
            case PdfDictionary dictionary:
                foreach (var (_, entry) in dictionary.Entries)
                    Collect(entry, text, depth + 1);
                break;
        }
    }

    /// <summary>The characters of a page as our reader extracts them, whitespace left out.</summary>
    public static string Characters(PdfDocument document, int page)
        => string.Concat(Ok(document.ExtractPageText(page)).Characters.Select(c => c.Text)).Replace(" ", "", StringComparison.Ordinal);
}
