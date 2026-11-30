using System.Buffers.Binary;
using System.Text;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Reads IPTC-IIM (IIM 4.2, the "IPTC header"): a sequence of datasets, each a tag marker 0x1C, a record, a number, a
///     length, and the value; a length with its top bit set gives the size of a longer length that follows.
/// </summary>
/// <remarks>
///     A block is bounded by <see cref="MetadataLimits.MaximumIptcBytes" /> and <see cref="MetadataLimits.MaximumIptcDataSets" />;
///     a dataset declaring a length past the limit is refused. A block that stops making sense (a byte other than the tag
///     marker where a dataset starts, a value running past the end) is damaged: it is read as far as it goes, as ExifTool
///     reads it.
/// </remarks>
public static class IptcReader
{
    private const byte TagMarker = 0x1C;

    // The envelope's coded character set (1:90) naming UTF-8: ESC % G (ISO 2022).
    private static ReadOnlySpan<byte> Utf8Escape => [0x1B, 0x25, 0x47];

    private static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    /// <summary>
    ///     The IPTC-IIM of an image file: a JPEG's Photoshop APP13 resources, a PNG's "Raw profile type iptc" text, a TIFF's
    ///     tag 33723 or Photoshop resources. Null when the file carries none.
    /// </summary>
    /// <exception cref="MetadataException">The block is over <paramref name="limits" />.</exception>
    public static IptcData? FromImage(ReadOnlySpan<byte> file, MetadataLimits? limits = null)
    {
        limits ??= MetadataLimits.Default;
        return EmbeddedIptc.Find(file, limits) is { } block ? Read(block, limits) : null;
    }

    /// <summary>An IPTC-IIM block as stored: the datasets, without any container around them.</summary>
    /// <exception cref="MetadataException">The block, or a dataset's declared length, is over <paramref name="limits" />.</exception>
    public static IptcData Read(ReadOnlySpan<byte> block, MetadataLimits? limits = null)
    {
        limits ??= MetadataLimits.Default;
        if (block.Length > limits.MaximumIptcBytes)
            throw new MetadataException($"The IPTC block is {block.Length} bytes; the limit is {limits.MaximumIptcBytes}.", MetadataError.TooLarge);

        var raw = new List<(byte Record, byte Number, byte[] Value)>();
        var at = 0;
        var damaged = false;
        while (at < block.Length && block[at] == TagMarker)
        {
            if (raw.Count == limits.MaximumIptcDataSets)
                throw new MetadataException($"The IPTC block lists more than {limits.MaximumIptcDataSets} datasets.", MetadataError.TooManyEntries);
            if (ReadDataSet(block, at, limits) is not { } dataSet)
            {
                damaged = true;
                break;
            }

            raw.Add((dataSet.Record, dataSet.Number, block.Slice(dataSet.Start, dataSet.Length).ToArray()));
            at = dataSet.Start + dataSet.Length;
        }

        // What is left unread after the last dataset is padding when it is all zeros, as writers pad a resource.
        damaged |= block[at..].ContainsAnyExcept((byte)0);
        var utf8 = raw.Any(d => d is { Record: 1, Number: 90 } && d.Value.AsSpan().StartsWith(Utf8Escape));
        var encoding = utf8 ? Encoding.UTF8 : Windows1252;
        return new IptcData(block.ToArray(), utf8, [.. raw.Select(d => new IptcDataSet(d.Record, d.Number, d.Value, encoding))], damaged);
    }

    // The dataset at `at`: its record, number, where its value starts and how long it is; null when it runs past the end.
    private static (byte Record, byte Number, int Start, int Length)? ReadDataSet(ReadOnlySpan<byte> block, int at, MetadataLimits limits)
    {
        if (at + 5 > block.Length)
            return null;
        var record = block[at + 1];
        var number = block[at + 2];
        long length = BinaryPrimitives.ReadUInt16BigEndian(block[(at + 3)..]);
        var start = at + 5;
        if (length >= 0x8000)
        {
            // An extended dataset: the low 15 bits count the bytes of the length that follows.
            var size = (int)(length & 0x7FFF);
            if (size is 0 or > 4 || start + size > block.Length)
                return null;
            length = 0;
            foreach (var b in block.Slice(start, size))
                length = length << 8 | b;
            start += size;
            if (length > limits.MaximumIptcBytes)
                throw new MetadataException($"An IPTC dataset declares {length} bytes; the limit is {limits.MaximumIptcBytes}.", MetadataError.TooLarge);
        }

        return length > block.Length - start ? null : (record, number, start, (int)length);
    }
}
