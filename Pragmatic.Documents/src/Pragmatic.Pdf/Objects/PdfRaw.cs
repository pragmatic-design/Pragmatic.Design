using System.Buffers;

namespace Pragmatic.Pdf.Objects;

/// <summary>
///     Bytes written into the file exactly as given: for the few places where the byte layout itself
///     matters, such as a signature's <c>/ByteRange</c>, whose numbers are patched in place after the
///     file is laid out and so must keep a fixed width.
/// </summary>
internal sealed class PdfRaw : PdfObject
{
    public PdfRaw(byte[] bytes) => Bytes = bytes;

    public byte[] Bytes { get; }

    public override void WriteTo(IBufferWriter<byte> output) => output.Write(Bytes);
}
