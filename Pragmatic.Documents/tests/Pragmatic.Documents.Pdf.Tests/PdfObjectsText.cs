using System.Buffers;
using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf.Tests;

/// <summary>
///     Every object of a file written out as text, read through the reader: the dictionaries the renderer puts in
///     compressed object streams are not in the file's bytes as text, so a test that looks for a key or a name looks here.
/// </summary>
internal static class PdfObjectsText
{
    public static string Of(byte[] pdf)
    {
        var reader = PdfDocumentReader.Open(pdf);
        var output = new ArrayBufferWriter<byte>();
        for (var number = 1; number <= reader.HighestObjectNumber; number++)
        {
            // A stream is a dictionary that holds its data apart: written, it is its dictionary alone.
            reader.GetObject(new PdfReference(number)).WriteTo(output);
            output.Write("\n"u8);
        }

        return Encoding.Latin1.GetString(output.WrittenSpan);
    }
}
