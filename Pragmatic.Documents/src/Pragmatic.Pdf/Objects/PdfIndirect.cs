using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Objects;

/// <summary>An indirect reference used as a value: <c>12 0 R</c>.</summary>
internal sealed class PdfIndirect : PdfObject
{
    public PdfIndirect(PdfReference reference) => Reference = reference;

    public PdfReference Reference { get; }

    public override void WriteTo(IBufferWriter<byte> output)
    {
        PdfNumber.WriteNumber(output, Reference.Number);
        output.Write(" "u8);
        PdfNumber.WriteNumber(output, Reference.Generation);
        output.Write(" R"u8);
    }
}
