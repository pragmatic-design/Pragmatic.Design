namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     One 12-byte entry of a TIFF directory as the file stores it: the tag, type and count, the 4-byte field that holds the
///     value or its offset, and where a value too long for the field lies (an offset of -1 when it is in the field).
/// </summary>
internal sealed record TiffField(ushort Tag, ushort Type, uint Count, byte[] Field, long ValueOffset, long ValueLength)
{
    /// <summary>Whether the type is one TIFF defines, so the value's length is known.</summary>
    public bool Known => ValueLength >= 0;
}
