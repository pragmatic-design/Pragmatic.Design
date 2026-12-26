using System.Buffers;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Writing;

/// <summary>
///     An object of a read document written as it is, each reference in it written as the number the copier mapped it
///     to: what a deep copy would write, without the copy. Every reference must be mapped before it is written, which
///     <see cref="PdfObjectCopier.Drain" /> does.
/// </summary>
internal sealed class PdfRemappedObject(PdfObjectCopier copier, PdfDocumentReader source, PdfObject value) : PdfObject
{
    public override void WriteTo(IBufferWriter<byte> output) => WriteTo(output, null);

    public override void WriteTo(IBufferWriter<byte> output, Func<byte[], byte[]>? encryptString) => Write(output, value, encryptString);

    private void Write(IBufferWriter<byte> output, PdfObject item, Func<byte[], byte[]>? encryptString)
    {
        switch (item)
        {
            case PdfIndirect indirect:
                var target = copier.Mapped(source, indirect.Reference);
                PdfNumber.WriteNumber(output, target.Number);
                output.Write(" "u8);
                PdfNumber.WriteNumber(output, target.Generation);
                output.Write(" R"u8);
                break;
            case PdfArray array:
                output.Write("["u8);
                for (var i = 0; i < array.Count; i++)
                {
                    if (i > 0)
                        output.Write(" "u8);
                    Write(output, array[i], encryptString);
                }

                output.Write("]"u8);
                break;
            case PdfStream:
                throw new InvalidOperationException("A stream is written through the file writer, which sets its length.");
            case PdfDictionary dictionary:
                output.Write("<<"u8);
                foreach (var (name, entry) in dictionary.Entries)
                {
                    name.WriteTo(output);
                    output.Write(" "u8);
                    Write(output, entry, encryptString);
                }

                output.Write(">>"u8);
                break;
            default:
                item.WriteTo(output, encryptString); // numbers, names, strings, booleans, null
                break;
        }
    }
}
