using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Tests.Opening;

/// <summary>Files written for one test each, through the object writer: what they hold is read back by PdfPig as well.</summary>
internal static class TestFiles
{
    /// <summary>A file of one page, with the page entries, catalog entries and information dictionary a test gives.</summary>
    public static byte[] Write(Action<PdfDictionary>? page = null, PdfDictionary? info = null, Action<PdfDocumentWriter>? document = null)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output))
        {
            var dictionary = new PdfDictionary().Set("MediaBox", PdfArray.OfNumbers(0, 0, 595, 842));
            page?.Invoke(dictionary);
            writer.AddPage(dictionary);
            document?.Invoke(writer);
            writer.Finish(info);
        }

        return output.ToArray();
    }

    /// <summary>An array holding an array, <paramref name="depth" /> levels down to a number.</summary>
    public static PdfObject Nested(int depth)
    {
        PdfObject value = PdfNumber.Of(1);
        for (var i = 0; i < depth; i++)
        {
            var array = new PdfArray(1);
            array.Add(value);
            value = array;
        }

        return value;
    }
}
