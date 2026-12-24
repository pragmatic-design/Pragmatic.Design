using System.Buffers.Binary;

namespace Pragmatic.Pdf.Reading;

/// <summary>Where an object is: at an offset in the file, inside an object stream, or free.</summary>
internal readonly record struct XrefEntry(XrefEntryKind Kind, long Offset, int Generation, int StreamNumber, int IndexInStream)
{
    public static XrefEntry AtOffset(long offset, int generation) => new(XrefEntryKind.Offset, offset, generation, 0, 0);

    public static XrefEntry InStream(int streamNumber, int index) => new(XrefEntryKind.InStream, 0, 0, streamNumber, index);
}
