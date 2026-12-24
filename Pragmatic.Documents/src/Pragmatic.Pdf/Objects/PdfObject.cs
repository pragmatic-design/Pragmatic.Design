using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Objects;

/// <summary>
///     The PDF object types of ISO 32000-1 §7.3, as the writer takes them and the reader (later) hands
///     them out. Every object serialises itself into a buffer writer in the file's syntax.
/// </summary>
internal abstract class PdfObject
{
    public abstract void WriteTo(IBufferWriter<byte> output);

    /// <summary>
    ///     Writes the object with its strings passed through <paramref name="encryptString" /> (the file's
    ///     security handler, bound to the object being written); containers hand it down. Null writes plain.
    /// </summary>
    public virtual void WriteTo(IBufferWriter<byte> output, Func<byte[], byte[]>? encryptString) => WriteTo(output);
}
