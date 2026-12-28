using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     Splits JBIG2 data into segments (T.88 7.2): a stream of segments one after the other, as PDF embeds them, or a
///     file (Annex D.4) in sequential or random-access organisation.
/// </summary>
/// <remarks>
///     Damage ends the reading instead of failing it: a header cut short is the end, and a segment whose data runs past
///     the end keeps what there is, so a truncated stream still gives the regions before the cut.
/// </remarks>
internal static class Jbig2SegmentReader
{
    private static ReadOnlySpan<byte> FileId => [0x97, 0x4A, 0x42, 0x32, 0x0D, 0x0A, 0x1A, 0x0A];

    private const uint UnknownLength = 0xFFFFFFFF;

    public static bool IsFile(ReadOnlySpan<byte> data) => data.StartsWith(FileId);

    /// <summary>The segments of a stream of segments, each header followed by its data.</summary>
    public static List<Jbig2Segment> Sequential(ReadOnlyMemory<byte> data)
    {
        var segments = new List<Jbig2Segment>();
        var at = 0;
        while (ReadHeader(data.Span, ref at) is { } header)
        {
            var length = header.Length;
            uint? rows = null;
            if (length == UnknownLength)
            {
                if (header.Type != Jbig2Segment.ImmediateGeneric)
                    throw new ImageDecodeException($"JBIG2: segment {header.Number} of type {header.Type} has no length; only an immediate generic region may.");
                (length, rows) = UnknownLengthOf(data.Span[at..]);
            }

            var available = (int)Math.Min(length, (uint)(data.Length - at));
            var body = data.Slice(at, available);
            if (rows is not null)
                body = body[..^4];
            segments.Add(new Jbig2Segment(header.Number, header.Type, header.Referred, body, rows));
            at += available;
            if (header.Type == Jbig2Segment.EndOfFile)
                break;
        }

        return segments;
    }

    /// <summary>The segments of a JBIG2 file: its header (D.4.1), then its segments in either organisation.</summary>
    public static List<Jbig2Segment> File(ReadOnlyMemory<byte> data)
    {
        var span = data.Span;
        if (!IsFile(span) || span.Length < 9)
            throw new ImageDecodeException("JBIG2: the data does not start with the file header.");
        var flags = span[8];
        var at = (flags & 0x02) != 0 ? 9 : 13;
        if (at > span.Length)
            throw new ImageDecodeException("JBIG2: the file header is cut short.");
        if ((flags & 0x01) != 0)
            return Sequential(data[at..]);

        // Random-access organisation: every header, up to the end of file, then every segment's data in that order.
        var headers = new List<Header>();
        while (ReadHeader(span, ref at) is { } header)
        {
            if (header.Length == UnknownLength)
                throw new ImageDecodeException("JBIG2: a segment of unknown length in a random-access file.");
            headers.Add(header);
            if (header.Type == Jbig2Segment.EndOfFile)
                break;
        }

        var segments = new List<Jbig2Segment>(headers.Count);
        foreach (var header in headers)
        {
            var available = (int)Math.Min(header.Length, (uint)(data.Length - at));
            segments.Add(new Jbig2Segment(header.Number, header.Type, header.Referred, data.Slice(at, available)));
            at += available;
        }

        return segments;
    }

    private static Header? ReadHeader(ReadOnlySpan<byte> data, ref int at)
    {
        var start = at;
        if (data.Length - start < 6)
            return null;
        var number = BinaryPrimitives.ReadUInt32BigEndian(data[start..]);
        var flags = data[start + 4];
        long position = start + 5;
        long count = data[(int)position] >> 5;
        if (count == 7)
        {
            if (data.Length - position < 4)
                return null;
            count = BinaryPrimitives.ReadUInt32BigEndian(data[(int)position..]) & 0x1FFFFFFF;
            position += 4 + (count + 8) / 8;
        }
        else if (count > 4)
        {
            throw new ImageDecodeException($"JBIG2: segment {number} refers to {count} segments in the short form, which allows 4.");
        }
        else
        {
            position++;
        }

        var size = number <= 256 ? 1 : number <= 65536 ? 2 : 4;
        var pageSize = (flags & 0x40) != 0 ? 4 : 1;
        if (position + count * size + pageSize + 4 > data.Length)
            return null;
        return ReadRest(data, number, flags, (int)position, (int)count, size, pageSize, ref at);
    }

    private static Header ReadRest(ReadOnlySpan<byte> data, uint number, byte flags, int position, int count, int size, int pageSize, ref int at)
    {
        var referred = new uint[count];
        for (var i = 0; i < count; i++, position += size)
        {
            referred[i] = size switch
            {
                1 => data[position],
                2 => BinaryPrimitives.ReadUInt16BigEndian(data[position..]),
                _ => BinaryPrimitives.ReadUInt32BigEndian(data[position..]),
            };
        }

        position += pageSize;
        var length = BinaryPrimitives.ReadUInt32BigEndian(data[position..]);
        at = position + 4;
        return new Header(number, flags & 0x3F, referred, length);
    }

    // 7.2.7: the data of an immediate generic region of unknown length ends with 0x0000 (MMR) or 0xFFAC (arithmetic
    // coding), then four bytes of row count. Neither pair occurs inside the coded data, which the search starts at,
    // past the region information, the flags and the adaptive pixels. Without the end, the rest is the region's.
    private static (uint Length, uint? Rows) UnknownLengthOf(ReadOnlySpan<byte> data)
    {
        if (data.Length < 18)
            return ((uint)data.Length, null);
        var mmr = (data[17] & 1) != 0;
        var coded = 18 + (mmr ? 0 : ((data[17] >> 1) & 3) == 0 ? 8 : 2);
        if (data.Length < coded)
            return ((uint)data.Length, null);
        ReadOnlySpan<byte> end = mmr ? [0x00, 0x00] : [0xFF, 0xAC];
        var found = data[coded..].IndexOf(end);
        var rows = coded + found + 2;
        return found >= 0 && rows + 4 <= data.Length
            ? ((uint)(rows + 4), BinaryPrimitives.ReadUInt32BigEndian(data[rows..]))
            : ((uint)data.Length, null);
    }

    private sealed record Header(uint Number, int Type, uint[] Referred, uint Length);
}
