using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Objects;

/// <summary>
///     A string. Written as a hexadecimal string, which needs no escaping and is unambiguous for any
///     byte; text strings for the document information take PDFDocEncoding or UTF-16BE with a byte order
///     mark (<see cref="FromText" />), where the characters ask for it.
/// </summary>
internal sealed class PdfString : PdfObject
{
    public PdfString(ReadOnlyMemory<byte> bytes) => Bytes = bytes;

    public ReadOnlyMemory<byte> Bytes { get; }

    /// <summary>
    ///     A text string: PDFDocEncoding when every character is printable ASCII (where the two agree),
    ///     UTF-16BE with a byte order mark otherwise.
    /// </summary>
    public static PdfString FromText(string text)
    {
        var ascii = true;
        foreach (var c in text)
        {
            if (c is < (char)0x20 or > (char)0x7E)
            {
                ascii = false;
                break;
            }
        }

        if (ascii)
            return new PdfString(Encoding.ASCII.GetBytes(text));

        var utf16 = new byte[2 + text.Length * 2];
        utf16[0] = 0xFE;
        utf16[1] = 0xFF;
        Encoding.BigEndianUnicode.GetBytes(text, utf16.AsSpan(2));
        return new PdfString(utf16);
    }

    public override void WriteTo(IBufferWriter<byte> output) => WriteHex(output, Bytes.Span);

    public override void WriteTo(IBufferWriter<byte> output, Func<byte[], byte[]>? encryptString)
        => WriteHex(output, encryptString is null ? Bytes.Span : encryptString(Bytes.ToArray()));

    private static void WriteHex(IBufferWriter<byte> output, ReadOnlySpan<byte> bytes)
    {
        var span = output.GetSpan(bytes.Length * 2 + 2);
        span[0] = (byte)'<';
        var i = 1;
        foreach (var b in bytes)
        {
            span[i++] = PdfName.Hex(b >> 4);
            span[i++] = PdfName.Hex(b & 15);
        }

        span[i++] = (byte)'>';
        output.Advance(i);
    }
}
