namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     Tier-2 (T.800 B.9, B.10): reads the packets of the tile in layer-resolution-component-position order, and gives
///     each code-block the passes and bytes its packets carry. A packet that runs past the data is cut where the data
///     ends, as a truncated codestream decodes to what it holds.
/// </summary>
internal sealed class Jpeg2000PacketReader(Jpeg2000Header header, Jpeg2000TileComponent[] components)
{
    private const int SopMarker = 0xFF91, EphMarker = 0xFF92;
    private readonly ReadOnlyMemory<byte> _data = header.TileData;
    private int _position;

    public void ReadAll()
    {
        var maxLevels = components.Max(c => c.Style.Levels);
        for (var layer = 0; layer < header.Layers; layer++)
        {
            for (var r = 0; r <= maxLevels; r++)
            {
                foreach (var component in components)
                {
                    if (r <= component.Style.Levels && component.Resolutions[r].HasPacket)
                        ReadPacket(component, component.Resolutions[r], layer);
                }
            }
        }
    }

    private void ReadPacket(Jpeg2000TileComponent component, Jpeg2000Resolution resolution, int layer)
    {
        if (header.UsesSop && IsMarker(_position, SopMarker))
            _position += 6;

        var bits = new Jpeg2000PacketBitReader(_data, _position);
        var nonEmpty = bits.ReadBit() == 1;
        if (nonEmpty)
        {
            foreach (var band in resolution.Bands)
            {
                for (var i = 0; i < band.CodeBlocks.Length; i++)
                    ReadContribution(bits, component.Style.CodeBlockStyle, band, i, layer);
            }
        }

        bits.Align();
        _position = bits.Position;
        if (header.UsesEph && IsMarker(_position, EphMarker))
            _position += 2;
        if (!nonEmpty)
            return;

        foreach (var band in resolution.Bands)
        {
            foreach (var block in band.CodeBlocks)
            {
                foreach (var (segment, passes, length) in block.Pending)
                {
                    var available = Math.Clamp(_data.Length - _position, 0, length);
                    segment.Pieces.Add((Math.Min(_position, _data.Length), available));
                    segment.Passes += passes;
                    block.Passes += passes;
                    _position += available;
                }

                block.Pending.Clear();
            }
        }
    }

    // A code-block's share of a packet header (B.10.4 to B.10.7).
    private static void ReadContribution(Jpeg2000PacketBitReader bits, int style, Jpeg2000Band band, int index, int layer)
    {
        var block = band.CodeBlocks[index];
        int x = index % band.BlocksAcross, y = index / band.BlocksAcross;
        var firstInclusion = !block.IsIncluded;
        var included = firstInclusion ? band.Inclusion!.IsBelow(bits, x, y, layer + 1) : bits.ReadBit() == 1;
        if (!included)
            return;

        if (firstInclusion)
        {
            block.IsIncluded = true;
            block.ZeroBitPlanes = band.ZeroBitPlanes!.Value(bits, x, y);
        }

        var newPasses = PassCount(bits);
        while (bits.ReadBit() == 1)
        {
            block.LBlock++;
            if (block.LBlock > 31)
                throw new ImageDecodeException("JPEG 2000: a packet header raises a code-block's length bits past 31.");
        }

        var pass = block.Passes;
        var segment = block.Segments.Count > 0 ? block.Segments[^1] : null;
        while (newPasses > 0)
        {
            if (segment is null || segment.Passes + PendingPasses(block, segment) == segment.MaxPasses)
            {
                segment = NewSegment(style, pass);
                block.Segments.Add(segment);
            }

            var taken = Math.Min(newPasses, segment.MaxPasses - segment.Passes - PendingPasses(block, segment));
            var lengthBits = block.LBlock + Log2(taken);
            if (lengthBits > 31)
                throw new ImageDecodeException("JPEG 2000: a packet header codes a length in more bits than a length can have.");
            var length = bits.ReadBits(lengthBits);
            block.Pending.Add((segment, taken, length));
            newPasses -= taken;
            pass += taken;
        }
    }

    private static int PendingPasses(Jpeg2000CodeBlock block, Jpeg2000CodeBlockSegment segment)
    {
        var passes = 0;
        foreach (var pending in block.Pending)
        {
            if (pending.Segment == segment)
                passes += pending.Passes;
        }

        return passes;
    }

    // Where a segment ends (D.4.1): at every pass when each is terminated; in the bypass after the first ten passes, then
    // after each pair of raw passes and each arithmetic cleanup pass; otherwise never.
    private static Jpeg2000CodeBlockSegment NewSegment(int style, int firstPass)
    {
        var bypass = (style & Jpeg2000CodingStyle.Bypass) != 0;
        var raw = bypass && firstPass >= 10 && firstPass % 3 != 0;
        if ((style & Jpeg2000CodingStyle.TerminateEachPass) != 0)
            return new Jpeg2000CodeBlockSegment(firstPass, 1, raw);
        if (!bypass)
            return new Jpeg2000CodeBlockSegment(firstPass, int.MaxValue, false);
        if (firstPass < 10)
            return new Jpeg2000CodeBlockSegment(firstPass, 10 - firstPass, false);
        return new Jpeg2000CodeBlockSegment(firstPass, raw ? 2 : 1, raw);
    }

    // The number of coding passes (Table B.4).
    private static int PassCount(Jpeg2000PacketBitReader bits)
    {
        if (bits.ReadBit() == 0)
            return 1;
        if (bits.ReadBit() == 0)
            return 2;
        var value = bits.ReadBits(2);
        if (value != 3)
            return 3 + value;
        value = bits.ReadBits(5);
        if (value != 31)
            return 6 + value;
        return 37 + bits.ReadBits(7);
    }

    private static int Log2(int value)
    {
        var log = 0;
        while ((value >>= 1) != 0)
            log++;
        return log;
    }

    private bool IsMarker(int position, int marker) =>
        position + 2 <= _data.Length && _data.Span[position] == marker >> 8 && _data.Span[position + 1] == (marker & 0xFF);
}
