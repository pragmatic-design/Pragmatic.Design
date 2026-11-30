using System.Buffers.Binary;
using System.Text;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     An EXIF block being changed: set or remove single tags, a whole directory or the thumbnail, then
///     <see cref="ToBlock" />. Made from an <see cref="ExifData" />, it keeps every tag it read, in the block's byte order.
/// </summary>
/// <remarks>
///     <para>
///         The directory pointers and the thumbnail's offset and length are structure: the writer sets them, and setting
///         them by hand is refused. A directory is written when it holds a tag; IFD1 when it holds a tag or a thumbnail.
///     </para>
///     <para>
///         The maker note is written at the offset it was read from, since makers address its inside from the block's
///         start; what lay before it is zeros. A thumbnail stored as strips (StripOffsets in IFD1), not as one JPEG, is
///         not carried over, nor a tag of a type TIFF does not define, which the reader skips.
///     </para>
/// </remarks>
public sealed class ExifEditor
{
    private const ushort ExifPointer = 0x8769, GpsPointer = 0x8825, InteroperabilityPointer = 0xA005;
    private const ushort ThumbnailOffset = 0x0201, ThumbnailLength = 0x0202, StripOffsets = 0x0111, StripByteCounts = 0x0117;

    private readonly List<ExifEntry> _entries;
    private byte[]? _thumbnail;

    /// <summary>An empty block, big-endian unless <paramref name="bigEndian" /> says otherwise.</summary>
    public ExifEditor(bool bigEndian = true)
    {
        BigEndian = bigEndian;
        _entries = [];
    }

    /// <summary>A block holding every tag of <paramref name="source" />, and its thumbnail.</summary>
    public ExifEditor(ExifData source)
    {
        ArgumentNullException.ThrowIfNull(source);
        BigEndian = source.BigEndian;
        var strips = source.Find(ExifIfd.Thumbnail, StripOffsets) is not null;
        _entries = [];
        foreach (var entry in source.Entries)
        {
            if (entry.Ifd == ExifIfd.Thumbnail && entry.Tag is ThumbnailOffset or ThumbnailLength
                || strips && entry.Ifd == ExifIfd.Thumbnail && entry.Tag is StripOffsets or StripByteCounts)
                continue;
            _entries.Add(entry);
        }

        _thumbnail = source.HasThumbnail ? source.Thumbnail.ToArray() : null;
    }

    /// <summary>Whether the block is written big-endian (Motorola), as the values given to <see cref="SetRaw" /> must be.</summary>
    public bool BigEndian { get; }

    /// <summary>The tags as they stand, the structure the writer adds left out.</summary>
    public IReadOnlyList<ExifEntry> Entries => _entries;

    /// <summary>The thumbnail IFD1 will carry, or empty for none.</summary>
    public ReadOnlySpan<byte> Thumbnail => _thumbnail;

    /// <summary>Sets an ASCII tag. The NUL that ends it is added; the text is written as UTF-8.</summary>
    public ExifEditor SetText(ExifIfd ifd, ushort tag, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var bytes = new byte[Encoding.UTF8.GetByteCount(text) + 1];
        Encoding.UTF8.GetBytes(text, bytes);
        return Put(ifd, tag, ExifType.Ascii, bytes);
    }

    /// <summary>Sets a tag of Shorts.</summary>
    public ExifEditor SetShort(ExifIfd ifd, ushort tag, params ReadOnlySpan<ushort> values)
    {
        var bytes = new byte[values.Length * 2];
        for (var i = 0; i < values.Length; i++)
        {
            if (BigEndian)
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(i * 2), values[i]);
            else
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2), values[i]);
        }

        return Put(ifd, tag, ExifType.Short, bytes);
    }

    /// <summary>Sets a tag of Longs.</summary>
    public ExifEditor SetLong(ExifIfd ifd, ushort tag, params ReadOnlySpan<uint> values)
    {
        var bytes = new byte[values.Length * 4];
        for (var i = 0; i < values.Length; i++)
            Write32(bytes.AsSpan(i * 4), values[i]);
        return Put(ifd, tag, ExifType.Long, bytes);
    }

    /// <summary>Sets a tag of Rationals, each a numerator over a denominator.</summary>
    public ExifEditor SetRational(ExifIfd ifd, ushort tag, params ReadOnlySpan<(uint Numerator, uint Denominator)> values)
    {
        var bytes = new byte[values.Length * 8];
        for (var i = 0; i < values.Length; i++)
        {
            Write32(bytes.AsSpan(i * 8), values[i].Numerator);
            Write32(bytes.AsSpan(i * 8 + 4), values[i].Denominator);
        }

        return Put(ifd, tag, ExifType.Rational, bytes);
    }

    /// <summary>
    ///     Sets a tag of any type from its value's bytes, in the block's byte order (<see cref="BigEndian" />). The count is
    ///     the bytes over the type's size.
    /// </summary>
    public ExifEditor SetRaw(ExifIfd ifd, ushort tag, ExifType type, ReadOnlySpan<byte> value)
    {
        var size = ExifEntry.SizeOf(type);
        if (size == 0)
            throw new ArgumentOutOfRangeException(nameof(type), type, "TIFF defines no such type.");
        if (value.Length % size != 0)
            throw new ArgumentException($"A {type} value is a multiple of {size} bytes; {value.Length} is not.", nameof(value));
        return Put(ifd, tag, type, value.ToArray());
    }

    /// <summary>Removes a tag. Returns whether there was one.</summary>
    public bool Remove(ExifIfd ifd, ushort tag) => _entries.RemoveAll(e => e.Ifd == ifd && e.Tag == tag) > 0;

    /// <summary>
    ///     Removes every tag of a directory, and so the directory. <see cref="ExifIfd.Exif" /> takes the interoperability
    ///     directory with it, its pointer being an Exif tag; <see cref="ExifIfd.Thumbnail" /> takes the thumbnail.
    ///     Returns how many tags went.
    /// </summary>
    public int RemoveDirectory(ExifIfd ifd)
    {
        if (ifd == ExifIfd.Thumbnail)
            _thumbnail = null;
        return _entries.RemoveAll(e => e.Ifd == ifd || ifd == ExifIfd.Exif && e.Ifd == ExifIfd.Interoperability);
    }

    /// <summary>Sets the JPEG thumbnail IFD1 carries; empty removes it, IFD1's other tags staying.</summary>
    public ExifEditor SetThumbnail(ReadOnlySpan<byte> jpeg)
    {
        _thumbnail = jpeg.IsEmpty ? null : jpeg.ToArray();
        return this;
    }

    /// <summary>The block as a TIFF structure, the form a PNG eXIf chunk stores; a JPEG's APP1 adds <c>Exif\0\0</c> before it.</summary>
    public byte[] ToBlock() => ExifWriter.Write(_entries, _thumbnail, BigEndian);

    private ExifEditor Put(ExifIfd ifd, ushort tag, ExifType type, byte[] value)
    {
        if (ifd is ExifIfd.Image && tag is ExifPointer or GpsPointer || ifd is ExifIfd.Exif && tag is InteroperabilityPointer)
            throw new ArgumentException($"Tag 0x{tag:X4} points to a directory; the writer sets it.", nameof(tag));
        if (ifd is ExifIfd.Thumbnail && tag is ThumbnailOffset or ThumbnailLength or StripOffsets or StripByteCounts)
            throw new ArgumentException($"Tag 0x{tag:X4} locates the thumbnail; set it with SetThumbnail.", nameof(tag));

        var entry = new ExifEntry(ifd, tag, type, (uint)(value.Length / ExifEntry.SizeOf(type)), value, BigEndian);
        var at = _entries.FindIndex(e => e.Ifd == ifd && e.Tag == tag);
        if (at < 0)
        {
            _entries.Add(entry);
        }
        else
        {
            _entries[at] = entry;
            _entries.RemoveAll(e => e.Ifd == ifd && e.Tag == tag && !ReferenceEquals(e, entry));
        }

        return this;
    }

    private void Write32(Span<byte> at, uint value)
    {
        if (BigEndian)
            BinaryPrimitives.WriteUInt32BigEndian(at, value);
        else
            BinaryPrimitives.WriteUInt32LittleEndian(at, value);
    }
}
