using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     Writes an AV1 payload into the container of an AVIF still image, the layout AV1 Image File Format 1.1 and MIAF
///     require of a single image: an <c>ftyp</c> box (<c>avif</c>, compatible with <c>avif</c>, <c>mif1</c> and
///     <c>miaf</c>); a <c>meta</c> box with a <c>pict</c> handler, item 1 as the primary item, its location, its
///     <c>av01</c> entry, and its properties, <c>ispe</c>, <c>pixi</c>, <c>av1C</c> (essential) and <c>colr</c>; then the
///     payload in <c>mdat</c>.
/// </summary>
internal static class AvifContainerWriter
{
    private const uint PrimaryId = 1;

    /// <param name="payload">The AV1 payload: the temporal unit's OBUs, a sequence header first.</param>
    /// <param name="width">The width the payload decodes to.</param>
    /// <param name="height">The height the payload decodes to.</param>
    /// <param name="configuration">The payload's <c>av1C</c> record.</param>
    /// <param name="colour">Its colour; an <c>nclx</c> box is written when it has code points, an <c>rICC</c> box when it has a profile.</param>
    public static byte[] Write(ReadOnlySpan<byte> payload, int width, int height, Av1Configuration configuration, AvifColour colour)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        var channels = configuration.Monochrome ? 1 : 3;

        var ftyp = 8 + 4 + 4 + (3 * 4);
        var hdlr = 8 + 4 + 4 + 4 + 12 + 1;
        var pitm = 8 + 4 + 2;
        var iloc = 8 + 4 + 2 + 2 + 2 + 2 + 2 + 4 + 4;
        var infe = 8 + 4 + 2 + 2 + 4 + 1;
        var iinf = 8 + 4 + 2 + infe;
        var ispe = 8 + 4 + 4 + 4;
        var pixi = 8 + 4 + 1 + channels;
        var av1C = 8 + configuration.Length;
        var nclx = colour.HasCodePoints ? 8 + 4 + AvifColour.CodePointsLength : 0;
        var icc = colour.IccProfile is null ? 0 : 8 + 4 + colour.IccProfile.Length;
        var properties = 2 + (nclx > 0 ? 1 : 0) + (icc > 0 ? 1 : 0) + 1;
        var ipco = 8 + ispe + pixi + av1C + nclx + icc;
        var ipma = 8 + 4 + 4 + 2 + 1 + properties;
        var iprp = 8 + ipco + ipma;
        var meta = 8 + 4 + hdlr + pitm + iloc + iinf + iprp;
        var mdatHeader = 8;
        var payloadOffset = ftyp + meta + mdatHeader;
        if ((long)payloadOffset + payload.Length > uint.MaxValue)
            throw new ArgumentException("The payload is too large for a 32-bit box.", nameof(payload));

        var file = new byte[payloadOffset + payload.Length];
        var w = new Cursor(file);

        w.Box(ftyp, "ftyp"u8);
        w.Bytes("avif"u8);
        w.U32(0);
        w.Bytes("avif"u8);
        w.Bytes("mif1"u8);
        w.Bytes("miaf"u8);

        w.Box(meta, "meta"u8);
        w.U32(0);

        w.Box(hdlr, "hdlr"u8);
        w.U32(0);
        w.U32(0); // pre_defined
        w.Bytes("pict"u8);
        w.Skip(12); // reserved
        w.Skip(1); // an empty name

        w.Box(pitm, "pitm"u8);
        w.U32(0);
        w.U16((ushort)PrimaryId);

        w.Box(iloc, "iloc"u8);
        w.U32(0);
        w.U8(0x44); // offsets and lengths of four bytes
        w.U8(0x00); // no base offset
        w.U16(1); // one item
        w.U16((ushort)PrimaryId);
        w.U16(0); // in this file
        w.U16(1); // one extent
        w.U32((uint)payloadOffset);
        w.U32((uint)payload.Length);

        w.Box(iinf, "iinf"u8);
        w.U32(0);
        w.U16(1);
        w.Box(infe, "infe"u8);
        w.U32(2u << 24);
        w.U16((ushort)PrimaryId);
        w.U16(0); // not protected
        w.Bytes("av01"u8);
        w.Skip(1); // an empty name

        w.Box(iprp, "iprp"u8);
        w.Box(ipco, "ipco"u8);
        w.Box(ispe, "ispe"u8);
        w.U32(0);
        w.U32((uint)width);
        w.U32((uint)height);
        w.Box(pixi, "pixi"u8);
        w.U32(0);
        w.U8((byte)channels);
        for (var c = 0; c < channels; c++)
            w.U8((byte)configuration.BitDepth);
        w.Box(av1C, "av1C"u8);
        configuration.WriteTo(w.Take(configuration.Length));
        if (nclx > 0)
        {
            w.Box(nclx, "colr"u8);
            w.Bytes("nclx"u8);
            w.U16((ushort)colour.Primaries);
            w.U16((ushort)colour.Transfer);
            w.U16((ushort)colour.Matrix);
            w.U8(colour.FullRange ? (byte)0x80 : (byte)0);
        }

        if (colour.IccProfile is { } iccProfile)
        {
            w.Box(icc, "colr"u8);
            w.Bytes("rICC"u8);
            w.Bytes(iccProfile);
        }

        w.Box(ipma, "ipma"u8);
        w.U32(0);
        w.U32(1); // one item
        w.U16((ushort)PrimaryId);
        w.U8((byte)properties);
        w.U8(1); // ispe
        w.U8(2); // pixi
        w.U8(0x80 | 3); // av1C, essential: a reader that cannot decode AV1 must not show the item
        for (var index = 4; index <= properties; index++)
            w.U8((byte)index); // colr

        w.Box(mdatHeader + payload.Length, "mdat"u8);
        w.Bytes(payload);
        return w.Position == file.Length ? file : throw new InvalidOperationException("The AVIF container's sizes do not add up.");
    }

    private ref struct Cursor(Span<byte> buffer)
    {
        private readonly Span<byte> _buffer = buffer;

        public int Position { get; private set; }

        public void Box(int size, ReadOnlySpan<byte> type)
        {
            U32((uint)size);
            Bytes(type);
        }

        public void U8(byte value) => Take(1)[0] = value;

        public void U16(ushort value) => BinaryPrimitives.WriteUInt16BigEndian(Take(2), value);

        public void U32(uint value) => BinaryPrimitives.WriteUInt32BigEndian(Take(4), value);

        public void Bytes(ReadOnlySpan<byte> bytes) => bytes.CopyTo(Take(bytes.Length));

        public void Skip(int count) => Take(count);

        public Span<byte> Take(int count)
        {
            var field = _buffer.Slice(Position, count);
            Position += count;
            return field;
        }
    }
}
