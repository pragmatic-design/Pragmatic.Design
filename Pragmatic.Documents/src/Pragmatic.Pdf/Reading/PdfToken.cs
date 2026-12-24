using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Reading;

/// <summary>A token as a slice of the file: its kind and where it is. Decoding is on demand.</summary>
internal readonly record struct PdfToken(PdfTokenKind Kind, int Start, int Length)
{
    public int End => Start + Length;
}
