using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Tests.Jpeg2000;

/// <summary>
///     Rewrites a codestream of one tile in one tile-part so its packet headers travel packed (T.800 A.7.4, A.7.5): in a
///     PPM marker of the main header, or in PPT markers of the tile-part header, the packet bodies alone left after SOD.
///     OpenJPEG writes neither; the headers are moved where the decoder found them, so the rewritten codestream must decode to
///     the same samples as the original, and a header read from the wrong place cannot.
/// </summary>
internal static class Jpeg2000PackedHeaders
{
    private const int Sot = 0xFF90, Sod = 0xFF93, Ppm = 0xFF60, Ppt = 0xFF61, Eoc = 0xFFD9;

    // A marker segment holds at most 65,535 bytes after its marker; one byte of it is the index (Zppm, Zppt).
    private const int Chunk = 65535 - 3;

    /// <param name="codestream">A codestream of one tile in one tile-part.</param>
    /// <param name="headers">Each packet header, from its first byte to the end of its EPH marker, in the tile-part's data.</param>
    /// <param name="inMainHeader">PPM in the main header if true, PPT in the tile-part header otherwise.</param>
    public static byte[] Rewrite(byte[] codestream, IReadOnlyList<Range> headers, bool inMainHeader)
    {
        var sot = 2;
        while (Marker(codestream, sot) != Sot)
            sot += 2 + BinaryPrimitives.ReadUInt16BigEndian(codestream.AsSpan(sot + 2));
        var psot = (int)BinaryPrimitives.ReadUInt32BigEndian(codestream.AsSpan(sot + 6));
        var sod = sot + 12;
        while (Marker(codestream, sod) != Sod)
            sod += 2 + BinaryPrimitives.ReadUInt16BigEndian(codestream.AsSpan(sod + 2));
        var end = psot == 0 ? codestream.Length - 2 : sot + psot;
        var data = codestream.AsSpan(sod + 2, end - sod - 2);

        var packed = new List<byte>();
        var bodies = new List<byte>();
        var position = 0;
        foreach (var header in headers)
        {
            var (start, length) = header.GetOffsetAndLength(data.Length);
            bodies.AddRange(data[position..start]);
            packed.AddRange(data.Slice(start, length));
            position = start + length;
        }

        bodies.AddRange(data[position..]);

        var output = new List<byte>(codestream.AsSpan(0, sot).ToArray());
        if (inMainHeader)
        {
            // Nppm, then the headers of the one tile-part.
            var stream = new byte[4 + packed.Count];
            BinaryPrimitives.WriteUInt32BigEndian(stream, (uint)packed.Count);
            packed.CopyTo(stream, 4);
            Segments(output, Ppm, stream);
        }

        var tilePart = new List<byte>(codestream.AsSpan(sot, sod - sot).ToArray());
        if (!inMainHeader)
            Segments(tilePart, Ppt, [.. packed]);
        tilePart.AddRange([0xFF, 0x93]);
        tilePart.AddRange(bodies);
        var length32 = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length32, (uint)tilePart.Count);
        for (var i = 0; i < 4; i++)
            tilePart[6 + i] = length32[i];
        output.AddRange(tilePart);
        output.AddRange([Eoc >> 8, Eoc & 0xFF]);
        return [.. output];
    }

    private static void Segments(List<byte> into, int marker, byte[] content)
    {
        var index = 0;
        for (var offset = 0; offset < content.Length || index == 0; offset += Chunk, index++)
        {
            var size = Math.Min(Chunk, content.Length - offset);
            into.AddRange([(byte)(marker >> 8), (byte)marker, (byte)((size + 3) >> 8), (byte)(size + 3), (byte)index]);
            into.AddRange(content.AsSpan(offset, size).ToArray());
        }
    }

    private static int Marker(byte[] codestream, int at) => BinaryPrimitives.ReadUInt16BigEndian(codestream.AsSpan(at));
}
