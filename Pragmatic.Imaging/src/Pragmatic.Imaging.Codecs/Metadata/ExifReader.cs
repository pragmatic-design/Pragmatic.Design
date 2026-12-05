using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Reads an EXIF block, the TIFF structure of EXIF 2.3: IFD0 and the IFD1 it chains to, and the Exif, GPS and
///     interoperability directories their pointers name. The pointers themselves are structure, not tags, and are not
///     listed; the maker note is listed as the one Undefined value it is, its inside left to the camera maker's format.
/// </summary>
/// <remarks>
///     Every offset is checked against the block. A damaged block, an entry or directory pointing past its end, is read as
///     far as it goes, as ExifTool reads it. A hostile one is refused with a <see cref="MetadataException" />: over
///     <see cref="MetadataLimits" />, or a directory pointing back to one already read.
/// </remarks>
public static class ExifReader
{
    private const ushort ExifPointer = 0x8769, GpsPointer = 0x8825, InteroperabilityPointer = 0xA005;

    /// <summary>
    ///     The EXIF of an image file: a JPEG's APP1 <c>Exif</c> segment, a PNG's <c>eXIf</c> chunk, a WebP's <c>EXIF</c>
    ///     chunk, an AVIF's <c>Exif</c> item, or a TIFF's own directories. Null when the file carries none, or is none of these.
    /// </summary>
    /// <exception cref="MetadataException">The block is over <paramref name="limits" />, or loops.</exception>
    /// <exception cref="ImageDecodeException">The file is an AVIF whose container is too damaged to find the item in.</exception>
    public static ExifData? FromImage(ReadOnlySpan<byte> file, MetadataLimits? limits = null)
    {
        limits ??= MetadataLimits.Default;
        if (IsTiff(file))
            return Read(file, limits, wholeFile: true);
        var block = EmbeddedExif.Find(file);
        return block.Length == 0 ? null : Read(file.Slice(block.Offset, block.Length), limits, wholeFile: false);
    }

    /// <summary>
    ///     An EXIF block as stored in a container, the TIFF header first, after an optional <c>Exif\0\0</c>. Null when it
    ///     does not start with a TIFF header.
    /// </summary>
    /// <exception cref="MetadataException">The block is over <paramref name="limits" />, or loops.</exception>
    public static ExifData? Read(ReadOnlySpan<byte> block, MetadataLimits? limits = null) => Read(block, limits ?? MetadataLimits.Default, wholeFile: false);

    private static ExifData? Read(ReadOnlySpan<byte> block, MetadataLimits limits, bool wholeFile)
    {
        if (block.StartsWith(ExifTiff.ExifHeader))
            block = block[ExifTiff.ExifHeader.Length..];
        if (!wholeFile && block.Length > limits.MaximumExifBytes)
            throw new MetadataException($"The EXIF block is {block.Length} bytes; the limit is {limits.MaximumExifBytes}.", MetadataError.TooLarge);
        if (!IsTiff(block))
            return null;

        var reader = new Walker(block, block[0] == 'M', limits);
        reader.Walk(reader.U32(4));
        return new ExifData(reader.Entries, reader.Thumbnail(), bigEndian: block[0] == 'M');
    }

    private static bool IsTiff(ReadOnlySpan<byte> data) =>
        data.Length >= 8 && (data.StartsWith("II*\0"u8) || data.StartsWith("MM\0*"u8));

    private ref struct Walker(ReadOnlySpan<byte> block, bool bigEndian, MetadataLimits limits)
    {
        private readonly ReadOnlySpan<byte> _block = block;
        private readonly HashSet<uint> _read = [];

        public List<ExifEntry> Entries { get; } = [];

        public void Walk(uint ifd0)
        {
            var next = Directory(ifd0, ExifIfd.Image);
            // IFD1, the thumbnail's, is the one IFD0 chains to; a chain past it is not EXIF.
            if (next != 0)
                Directory(next, ExifIfd.Thumbnail);
        }

        // Reads one directory, follows its pointers, and returns the offset of the next directory in its chain (0 for none).
        private uint Directory(uint offset, ExifIfd ifd)
        {
            if (offset == 0 || offset > (uint)_block.Length - 2)
                return 0;
            if (!_read.Add(offset))
                throw new MetadataException($"The EXIF directory at {offset} is reached twice: the block loops.", MetadataError.Cyclic);
            if (_read.Count > limits.MaximumDirectories)
                throw new MetadataException($"The EXIF block holds more than {limits.MaximumDirectories} directories.", MetadataError.TooManyEntries);

            int count = U16((int)offset);
            if (count > limits.MaximumEntriesPerDirectory)
                throw new MetadataException($"An EXIF directory lists {count} entries; the limit is {limits.MaximumEntriesPerDirectory}.", MetadataError.TooManyEntries);

            var entries = (int)offset + 2;
            for (var i = 0; i < count; i++)
            {
                var at = entries + i * 12;
                if (at > _block.Length - 12)
                    return 0;
                Entry(at, ifd);
            }

            var end = entries + count * 12;
            return end <= _block.Length - 4 ? U32(end) : 0;
        }

        private void Entry(int at, ExifIfd ifd)
        {
            var tag = U16(at);
            var type = (ExifType)U16(at + 2);
            var count = U32(at + 4);

            var pointed = (ifd, tag) switch
            {
                (ExifIfd.Image, ExifPointer) => ExifIfd.Exif,
                (ExifIfd.Image, GpsPointer) => ExifIfd.Gps,
                (ExifIfd.Exif, InteroperabilityPointer) => ExifIfd.Interoperability,
                _ => (ExifIfd?)null,
            };
            if (pointed is { } directory)
            {
                Directory(U32(at + 8), directory);
                return;
            }

            var size = ExifEntry.SizeOf(type);
            if (size == 0)
                return;
            var length = (ulong)size * count;
            ReadOnlySpan<byte> value;
            var valueOffset = -1;
            if (length <= 4)
            {
                value = _block.Slice(at + 8, (int)length);
            }
            else
            {
                var offset = U32(at + 8);
                if (length > (ulong)_block.Length || offset > (ulong)_block.Length - length)
                    return;
                valueOffset = (int)offset;
                value = _block.Slice(valueOffset, (int)length);
            }

            Entries.Add(new ExifEntry(ifd, tag, type, count, value.ToArray(), bigEndian, valueOffset));
        }

        // The JPEG thumbnail IFD1 locates (JPEGInterchangeFormat and its length), when it lies inside the block.
        public byte[]? Thumbnail()
        {
            double? offset = null, length = null;
            foreach (var entry in Entries)
            {
                if (entry.Ifd != ExifIfd.Thumbnail)
                    continue;
                if (entry.Tag == 0x0201)
                    offset = entry.First;
                else if (entry.Tag == 0x0202)
                    length = entry.First;
            }

            if (offset is not { } o || length is not { } l || o < 0 || l <= 0 || o + l > _block.Length)
                return null;
            return _block.Slice((int)o, (int)l).ToArray();
        }

        public ushort U16(int at) => bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(_block[at..]) : BinaryPrimitives.ReadUInt16LittleEndian(_block[at..]);

        public uint U32(int at) => bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(_block[at..]) : BinaryPrimitives.ReadUInt32LittleEndian(_block[at..]);
    }
}
