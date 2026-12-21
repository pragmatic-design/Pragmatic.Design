// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     Reads the low-overhead OBU stream (section 5.3) of one still picture as libaom's
///     <c>aom_decode_frame_from_obus</c> does, up to the tile group that completes the frame. Every refusal is an
///     <see cref="ImageDecodeException" />.
/// </summary>
internal static class Av1ObuReader
{
    private const int SequenceHeaderObu = 1;
    private const int TemporalDelimiterObu = 2;
    private const int FrameHeaderObu = 3;
    private const int TileGroupObu = 4;
    private const int MetadataObu = 5;
    private const int FrameObu = 6;
    private const int RedundantFrameHeaderObu = 7;
    private const int TileListObu = 8;
    private const int PaddingObu = 15;

    public static Av1Obus Read(ReadOnlySpan<byte> data)
    {
        Av1SequenceHeader? sequence = null;
        Av1FrameHeader? frame = null;
        Range[] tiles = [];
        var frameHeader = Range.All;
        var nextTile = 0;
        var position = 0;
        while (true)
        {
            if (position == data.Length)
                throw new ImageDecodeException(frame is null
                    ? "The AV1 stream ends before a frame."
                    : "The AV1 stream ends before the frame's last tile.");

            var (type, extension, temporalId, spatialId, payloadStart, payloadSize) = ReadHeader(data, position);
            var payload = data.Slice(payloadStart, payloadSize);
            position = payloadStart + payloadSize;
            if (type != TemporalDelimiterObu && type != SequenceHeaderObu && extension && sequence is not null &&
                !InOperatingPoint(sequence.OperatingPointIdc[0], temporalId, spatialId))
                continue;

            var consumed = payloadSize;
            switch (type)
            {
                case TemporalDelimiterObu:
                    if (frame is not null)
                        throw new ImageDecodeException("A new AV1 temporal unit starts before the frame is complete.");
                    consumed = 0;
                    break;
                case SequenceHeaderObu:
                    sequence = Av1SequenceHeaderReader.Read(payload, out consumed);
                    break;
                case FrameHeaderObu or FrameObu:
                    if (frame is not null)
                        throw new ImageDecodeException("The AV1 frame has a second frame header.");
                    if (sequence is null)
                        throw new ImageDecodeException("The AV1 frame comes before its sequence header.");
                    frame = Av1FrameHeaderReader.Read(
                        payload, sequence, temporalId, spatialId, type == FrameHeaderObu, out var headerBytes);
                    frameHeader = new Range(payloadStart, payloadStart + headerBytes);
                    tiles = new Range[frame.TileCols * frame.TileRows];
                    consumed = headerBytes;
                    if (type == FrameObu)
                    {
                        if (ReadTileGroup(payload[headerBytes..], payloadStart + headerBytes, frame, tiles, true,
                                ref nextTile))
                            return new Av1Obus(sequence, frame, tiles);
                        consumed = payloadSize;
                    }

                    break;
                case RedundantFrameHeaderObu:
                    if (frame is null)
                        throw new ImageDecodeException("An AV1 redundant frame header comes before the frame header.");
                    var original = data[frameHeader];
                    if (original.Length > payloadSize || !payload[..original.Length].SequenceEqual(original))
                        throw new ImageDecodeException("An AV1 redundant frame header differs from the frame header.");
                    consumed = original.Length;
                    break;
                case TileGroupObu:
                    if (frame is null || sequence is null)
                        throw new ImageDecodeException("An AV1 tile group comes before its frame header.");
                    if (ReadTileGroup(payload, payloadStart, frame, tiles, false, ref nextTile))
                        return new Av1Obus(sequence, frame, tiles);
                    break;
                case TileListObu:
                    throw new ImageDecodeException("AV1 large scale tile lists are not supported.");
                case MetadataObu or PaddingObu:
                    break;
                default:
                    if (payloadSize > 0 && payload.IndexOfAnyExcept((byte)0) < 0)
                        throw new ImageDecodeException("An unknown AV1 OBU has no trailing bits.");
                    break;
            }

            foreach (var padding in payload[consumed..])
                if (padding != 0)
                    throw new ImageDecodeException("An AV1 OBU has data past what its syntax reads.");
        }
    }

    private static (int Type, bool Extension, int TemporalId, int SpatialId, int PayloadStart, int PayloadSize) ReadHeader(
        ReadOnlySpan<byte> data, int position)
    {
        var first = data[position];
        if ((first & 0x80) != 0)
            throw new ImageDecodeException("An AV1 OBU has its forbidden bit set.");
        var type = (first >> 3) & 0xF;
        var hasExtension = (first & 0x04) != 0;
        if ((first & 0x02) == 0)
            throw new ImageDecodeException("An AV1 OBU has no size field: only the low-overhead format is read.");
        var at = position + 1;
        int temporalId = 0, spatialId = 0;
        if (hasExtension)
        {
            if (at >= data.Length)
                throw new ImageDecodeException("An AV1 OBU header ends inside its extension.");
            temporalId = data[at] >> 5;
            spatialId = (data[at] >> 3) & 3;
            at++;
        }

        var size = ReadLeb128(data, ref at);
        if (size > (ulong)(data.Length - at))
            throw new ImageDecodeException("An AV1 OBU is larger than the data that holds it.");
        return (type, hasExtension, temporalId, spatialId, at, (int)size);
    }

    /// <summary><c>leb128()</c>: at most eight bytes, the value at most 32 bits, as libaom accepts it.</summary>
    private static ulong ReadLeb128(ReadOnlySpan<byte> data, ref int at)
    {
        ulong value = 0;
        for (var i = 0; i < 8; i++)
        {
            if (at >= data.Length)
                throw new ImageDecodeException("An AV1 OBU size ends with the data.");
            var b = data[at++];
            value |= (ulong)(b & 0x7F) << (7 * i);
            if ((b & 0x80) != 0)
                continue;
            return value <= uint.MaxValue
                ? value
                : throw new ImageDecodeException("An AV1 OBU size exceeds 32 bits.");
        }

        throw new ImageDecodeException("An AV1 OBU size is longer than eight bytes.");
    }

    private static bool InOperatingPoint(int idc, int temporalId, int spatialId) =>
        idc == 0 || (((idc >> temporalId) & 1) != 0 && ((idc >> (spatialId + 8)) & 1) != 0);

    /// <summary>
    ///     Reads a tile group (section 5.11.1) into <paramref name="tiles" />, answering whether it held the frame's last
    ///     tile.
    /// </summary>
    private static bool ReadTileGroup(
        ReadOnlySpan<byte> payload, int offset, Av1FrameHeader frame, Range[] tiles, bool startImplicit,
        ref int nextTile)
    {
        var count = frame.TileCols * frame.TileRows;
        var bits = new Av1HeaderBits(payload);
        int start = 0, end = count - 1;
        if (count > 1 && bits.Flag())
        {
            if (startImplicit)
                throw new ImageDecodeException("The tile group of an AV1 frame OBU cannot name its tiles.");
            var tileBits = frame.TileColsLog2 + frame.TileRowsLog2;
            start = bits.Literal(tileBits);
            end = bits.Literal(tileBits);
        }

        if (start != nextTile || start > end || end >= count)
            throw new ImageDecodeException("An AV1 tile group's tiles are out of order or out of range.");
        while (bits.BitPosition % 8 != 0)
            if (bits.Bit() != 0)
                throw new ImageDecodeException("An AV1 tile group header is not followed by zero bits.");

        var at = bits.BytesRead;
        for (var tile = start; tile <= end; tile++)
        {
            if (at >= payload.Length)
                throw new ImageDecodeException("The AV1 data ends before all tiles were read.");
            int size;
            if (tile == end)
                size = payload.Length - at;
            else
            {
                if (frame.TileSizeBytes > payload.Length - at)
                    throw new ImageDecodeException("The AV1 data ends inside a tile size.");
                size = 1;
                for (var i = 0; i < frame.TileSizeBytes; i++)
                    size += payload[at + i] << (8 * i);
                at += frame.TileSizeBytes;
                if (size > payload.Length - at)
                    throw new ImageDecodeException("An AV1 tile is larger than the data that holds it.");
            }

            tiles[tile] = new Range(offset + at, offset + at + size);
            at += size;
        }

        nextTile = end == count - 1 ? 0 : end + 1;
        return end == count - 1;
    }
}
