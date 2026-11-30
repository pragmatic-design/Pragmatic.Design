namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>The field types of a TIFF/EXIF entry, with the numbers TIFF 6.0 gives them.</summary>
public enum ExifType : ushort
{
    Byte = 1,
    Ascii = 2,
    Short = 3,
    Long = 4,
    Rational = 5,
    SByte = 6,
    Undefined = 7,
    SShort = 8,
    SLong = 9,
    SRational = 10,
    Float = 11,
    Double = 12,
}
