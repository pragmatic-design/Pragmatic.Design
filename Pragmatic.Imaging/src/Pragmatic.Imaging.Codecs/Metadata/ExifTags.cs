namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     The numbers of the tags <see cref="ExifData" /> types, with the directory each belongs in (EXIF 2.32). Any other tag
///     is addressed by its number, as the standard or the camera maker defines it.
/// </summary>
public static class ExifTags
{
    /// <summary>ImageDescription, in <see cref="ExifIfd.Image" />.</summary>
    public const ushort ImageDescription = 0x010E;

    /// <summary>Make, in <see cref="ExifIfd.Image" />.</summary>
    public const ushort Make = 0x010F;

    /// <summary>Model, in <see cref="ExifIfd.Image" />.</summary>
    public const ushort Model = 0x0110;

    /// <summary>Orientation, in <see cref="ExifIfd.Image" />: a Short, 1 to 8.</summary>
    public const ushort Orientation = 0x0112;

    /// <summary>Software, in <see cref="ExifIfd.Image" />.</summary>
    public const ushort Software = 0x0131;

    /// <summary>Artist, in <see cref="ExifIfd.Image" />.</summary>
    public const ushort Artist = 0x013B;

    /// <summary>Copyright, in <see cref="ExifIfd.Image" />: the photographer's notice, a NUL, the editor's.</summary>
    public const ushort Copyright = 0x8298;

    /// <summary>ExposureTime, in <see cref="ExifIfd.Exif" />.</summary>
    public const ushort ExposureTime = 0x829A;

    /// <summary>FNumber, in <see cref="ExifIfd.Exif" />.</summary>
    public const ushort FNumber = 0x829D;

    /// <summary>PhotographicSensitivity (ISO), in <see cref="ExifIfd.Exif" />.</summary>
    public const ushort Iso = 0x8827;

    /// <summary>DateTimeOriginal, in <see cref="ExifIfd.Exif" />: <c>yyyy:MM:dd HH:mm:ss</c>.</summary>
    public const ushort DateTimeOriginal = 0x9003;

    /// <summary>OffsetTimeOriginal, in <see cref="ExifIfd.Exif" />: <c>+hh:mm</c>.</summary>
    public const ushort OffsetTimeOriginal = 0x9011;

    /// <summary>FocalLength, in <see cref="ExifIfd.Exif" />.</summary>
    public const ushort FocalLength = 0x920A;

    /// <summary>MakerNote, in <see cref="ExifIfd.Exif" />.</summary>
    public const ushort MakerNote = 0x927C;

    /// <summary>FocalLengthIn35mmFilm, in <see cref="ExifIfd.Exif" />.</summary>
    public const ushort FocalLengthIn35mmFilm = 0xA405;

    /// <summary>LensMake, in <see cref="ExifIfd.Exif" />.</summary>
    public const ushort LensMake = 0xA433;

    /// <summary>LensModel, in <see cref="ExifIfd.Exif" />.</summary>
    public const ushort LensModel = 0xA434;
}
