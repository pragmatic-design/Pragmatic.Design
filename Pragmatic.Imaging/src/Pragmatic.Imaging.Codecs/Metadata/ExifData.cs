using System.Globalization;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     An image's EXIF: every tag as <see cref="Entries" />, and the common ones typed. A typed property is null when the
///     block has no such tag, or a value that does not read as one (a date that is not a date).
/// </summary>
public sealed class ExifData
{
    private readonly byte[]? _thumbnail;

    internal ExifData(IReadOnlyList<ExifEntry> entries, byte[]? thumbnail, bool bigEndian)
    {
        Entries = entries;
        _thumbnail = thumbnail;
        BigEndian = bigEndian;
    }

    /// <summary>Whether the block is big-endian (Motorola); an <see cref="ExifEditor" /> made from it writes the same order.</summary>
    public bool BigEndian { get; }

    /// <summary>Every tag, in the order the block lists them, its directory pointers left out.</summary>
    public IReadOnlyList<ExifEntry> Entries { get; }

    /// <summary>The first entry of <paramref name="tag" /> in <paramref name="ifd" />, or null.</summary>
    public ExifEntry? Find(ExifIfd ifd, ushort tag)
    {
        foreach (var entry in Entries)
        {
            if (entry.Ifd == ifd && entry.Tag == tag)
                return entry;
        }

        return null;
    }

    // Cameras pad the maker, model and software fields with spaces to a fixed length; ExifTool trims them, and so do these.
    public string? Make => Text(ExifIfd.Image, 0x010F)?.TrimEnd(' ');

    public string? Model => Text(ExifIfd.Image, 0x0110)?.TrimEnd(' ');

    public string? Software => Text(ExifIfd.Image, 0x0131)?.TrimEnd(' ');

    public string? Artist => Text(ExifIfd.Image, 0x013B);

    /// <summary>
    ///     The copyright notice. EXIF stores the photographer's and the editor's as two strings, each ended by a NUL (a
    ///     space for an absent photographer); this gives them on two lines, the photographer's first, as ExifTool does:
    ///     trailing blanks removed, nothing after the second NUL.
    /// </summary>
    public string? Copyright
    {
        get
        {
            if (Find(ExifIfd.Image, 0x8298) is not { Type: ExifType.Ascii or ExifType.Undefined } entry)
                return null;
            var text = System.Text.Encoding.UTF8.GetString(entry.Value);
            var first = text.IndexOf('\0');
            if (first < 0)
                return text;
            var photographer = text[..first].TrimEnd(' ');
            var rest = text[(first + 1)..];
            var second = rest.IndexOf('\0');
            var editor = (second < 0 ? rest : rest[..second]).TrimEnd(' ');
            return editor.Length == 0 ? photographer : $"{photographer}\n{editor}";
        }
    }

    public string? ImageDescription => Text(ExifIfd.Image, 0x010E);

    /// <summary>The Orientation tag, 1 to 8.</summary>
    public int? Orientation => Find(ExifIfd.Image, 0x0112)?.First is { } o and >= 1 and <= 8 ? (int)o : null;

    /// <summary>When the picture was taken (DateTimeOriginal), in the camera's clock; its offset is <see cref="DateTakenOffset" />.</summary>
    public DateTime? DateTaken =>
        Text(ExifIfd.Exif, 0x9003) is { } text
        && DateTime.TryParseExact(text, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var taken)
            ? taken
            : null;

    /// <summary>The offset from UTC of <see cref="DateTaken" /> (OffsetTimeOriginal, EXIF 2.31), when the camera wrote one.</summary>
    public TimeSpan? DateTakenOffset =>
        Text(ExifIfd.Exif, 0x9011) is { Length: 6 } text && (text[0] is '+' or '-')
        && TimeSpan.TryParseExact(text[1..], @"hh\:mm", CultureInfo.InvariantCulture, out var offset)
            ? text[0] == '-' ? -offset : offset
            : null;

    /// <summary>The exposure time in seconds.</summary>
    public double? ExposureTime => Number(ExifIfd.Exif, 0x829A);

    /// <summary>The f-number.</summary>
    public double? FNumber => Number(ExifIfd.Exif, 0x829D);

    /// <summary>The ISO speed (PhotographicSensitivity).</summary>
    public int? Iso => Number(ExifIfd.Exif, 0x8827) is { } iso ? (int)iso : null;

    /// <summary>The lens's focal length in millimetres.</summary>
    public double? FocalLength => Number(ExifIfd.Exif, 0x920A);

    /// <summary>The focal length a 35 mm camera would need for the same view, in millimetres.</summary>
    public int? FocalLengthIn35mmFilm => Number(ExifIfd.Exif, 0xA405) is { } f ? (int)f : null;

    public string? LensMake => Text(ExifIfd.Exif, 0xA433);

    public string? LensModel => Text(ExifIfd.Exif, 0xA434);

    /// <summary>Where the picture was taken, when the GPS directory gives a latitude and a longitude with their references.</summary>
    public GpsPosition? Gps
    {
        get
        {
            if (Degrees(0x0001, 0x0002, 'S') is not { } latitude || Degrees(0x0003, 0x0004, 'W') is not { } longitude)
                return null;
            double? altitude = Number(ExifIfd.Gps, 0x0006) is { } metres && !double.IsNaN(metres)
                ? Find(ExifIfd.Gps, 0x0005) is { } reference && reference.Value is [1, ..] ? -metres : metres
                : null;
            return new GpsPosition(latitude, longitude, altitude);
        }
    }

    /// <summary>The camera maker's note (MakerNote), as stored: its format is the maker's own and is not read.</summary>
    public ExifEntry? MakerNote => Find(ExifIfd.Exif, 0x927C);

    /// <summary>The JPEG thumbnail IFD1 carries, or null.</summary>
    public ReadOnlySpan<byte> Thumbnail => _thumbnail;

    public bool HasThumbnail => _thumbnail is not null;

    private string? Text(ExifIfd ifd, ushort tag) => Find(ifd, tag)?.Text;

    private double? Number(ExifIfd ifd, ushort tag) => Find(ifd, tag)?.First;

    // Degrees, minutes and seconds as decimal degrees, negative when the reference is `negative` ('S' or 'W').
    private double? Degrees(ushort referenceTag, ushort valueTag, char negative)
    {
        if (Find(ExifIfd.Gps, referenceTag)?.Text is not { Length: > 0 } reference || Find(ExifIfd.Gps, valueTag)?.Numbers is not { Length: 3 } dms
            || dms.Any(double.IsNaN))
            return null;
        var degrees = dms[0] + dms[1] / 60 + dms[2] / 3600;
        return reference[0] == negative ? -degrees : degrees;
    }
}
