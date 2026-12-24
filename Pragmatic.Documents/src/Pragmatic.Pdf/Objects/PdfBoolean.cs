using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Objects;

internal sealed class PdfBoolean : PdfObject
{
    public static readonly PdfBoolean True = new(true);
    public static readonly PdfBoolean False = new(false);

    private PdfBoolean(bool value) => Value = value;

    public bool Value { get; }

    public static PdfBoolean Of(bool value) => value ? True : False;

    public override void WriteTo(IBufferWriter<byte> output) => output.Write(Value ? "true"u8 : "false"u8);
}
