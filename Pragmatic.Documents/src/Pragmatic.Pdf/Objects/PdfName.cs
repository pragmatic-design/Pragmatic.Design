using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Objects;

/// <summary>A name, written with its solidus and with the bytes outside the regular range escaped as <c>#xx</c>.</summary>
internal sealed class PdfName : PdfObject, IEquatable<PdfName>
{
    public PdfName(string value)
    {
        // "/" alone is a valid name, the empty one (§7.3.5): files in the wild carry it, and a reader must take it.
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
    }

    public string Value { get; }

    public bool Equals(PdfName? other) => other is not null && string.Equals(Value, other.Value, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as PdfName);

    public override int GetHashCode() => string.GetHashCode(Value, StringComparison.Ordinal);

    public override string ToString() => "/" + Value;

    public override void WriteTo(IBufferWriter<byte> output)
    {
        // The UTF-8 bytes on the stack, or rented for a name too long for it: a file writes thousands of names.
        var length = Encoding.UTF8.GetByteCount(Value);
        byte[]? rented = length > 256 ? ArrayPool<byte>.Shared.Rent(length) : null;
        Span<byte> utf8 = rented ?? stackalloc byte[256];
        utf8 = utf8[..Encoding.UTF8.GetBytes(Value, utf8)];

        var span = output.GetSpan(1 + 3 * utf8.Length);
        span[0] = (byte)'/';
        var n = 1;
        foreach (var b in utf8)
        {
            if (b is > 0x20 and < 0x7F && b is not ((byte)'#' or (byte)'/' or (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'%'))
            {
                span[n++] = b;
            }
            else
            {
                span[n++] = (byte)'#';
                span[n++] = Hex(b >> 4);
                span[n++] = Hex(b & 15);
            }
        }

        output.Advance(n);
        if (rented is not null)
            ArrayPool<byte>.Shared.Return(rented);
    }

    internal static byte Hex(int nibble) => (byte)(nibble < 10 ? '0' + nibble : 'A' + nibble - 10);
}
