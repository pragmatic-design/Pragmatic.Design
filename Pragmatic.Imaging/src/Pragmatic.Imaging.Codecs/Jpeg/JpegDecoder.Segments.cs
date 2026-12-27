using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>Reading the stream's segments: markers, segment lengths, and the quantisation and Huffman tables.</summary>
public static partial class JpegDecoder
{
    private static void ReadQuantizationTables(ReadOnlySpan<byte> segment, ushort[][] tables)
    {
        var at = 0;
        while (at < segment.Length)
        {
            var precision = segment[at] >> 4;
            var id = segment[at] & 15;
            if (id > 3)
                throw new ImageDecodeException("JPEG quantisation table id is above 3.");
            at++;
            var table = new ushort[64];
            if (precision == 0)
            {
                if (segment.Length - at < 64)
                    throw new ImageDecodeException("JPEG DQT segment is truncated.");
                for (var i = 0; i < 64; i++)
                    table[i] = segment[at + i];
                at += 64;
            }
            else
            {
                if (segment.Length - at < 128)
                    throw new ImageDecodeException("JPEG DQT segment is truncated.");
                for (var i = 0; i < 64; i++)
                    table[i] = BinaryPrimitives.ReadUInt16BigEndian(segment[(at + i * 2)..]);
                at += 128;
            }

            tables[id] = table;
        }
    }

    private static void ReadHuffmanTables(ReadOnlySpan<byte> segment, JpegHuffmanTable?[] dc, JpegHuffmanTable?[] ac)
    {
        var at = 0;
        while (at < segment.Length)
        {
            var kind = segment[at] >> 4;
            var id = segment[at] & 15;
            if (kind > 1 || id > 3)
                throw new ImageDecodeException("JPEG Huffman table class or id is out of range.");
            at++;
            if (segment.Length - at < 16)
                throw new ImageDecodeException("JPEG DHT segment is truncated.");
            var counts = segment.Slice(at, 16);
            var total = 0;
            foreach (var n in counts)
                total += n;
            at += 16;
            if (segment.Length - at < total)
                throw new ImageDecodeException("JPEG DHT segment is truncated.");
            var table = JpegHuffmanTableCache.Shared.Get(counts, segment.Slice(at, total));
            at += total;
            if (kind == 0)
                dc[id] = table;
            else
                ac[id] = table;
        }
    }

    /// <summary>Skips to the next marker from <paramref name="position" /> and returns the position after it.</summary>
    private static int NextMarker(ReadOnlySpan<byte> data, int position, out byte marker)
    {
        while (position < data.Length)
        {
            if (data[position] != 0xFF)
            {
                position++;
                continue;
            }

            while (position < data.Length && data[position] == 0xFF)
                position++;
            if (position >= data.Length)
                break;
            marker = data[position];
            if (marker == 0x00)
            {
                position++;
                continue;
            }

            return position + 1;
        }

        throw new ImageDecodeException("JPEG ends without an EOI marker.");
    }

    private static int ReadSegmentLength(ReadOnlySpan<byte> data, int position)
    {
        if (data.Length - position < 2)
            throw new ImageDecodeException("JPEG segment header is truncated.");
        var length = BinaryPrimitives.ReadUInt16BigEndian(data[position..]);
        if (length < 2 || data.Length - position < length)
            throw new ImageDecodeException("JPEG segment length runs past the end of the data.");
        return length;
    }
}
