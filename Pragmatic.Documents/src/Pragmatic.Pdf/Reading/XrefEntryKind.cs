using System.Buffers.Binary;

namespace Pragmatic.Pdf.Reading;

internal enum XrefEntryKind
{
    Free,
    Offset,
    InStream,
}
