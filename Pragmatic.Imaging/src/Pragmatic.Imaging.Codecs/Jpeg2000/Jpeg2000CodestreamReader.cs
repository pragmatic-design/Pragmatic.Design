using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     Reads the markers of a J2K codestream (T.800 Annex A) into a <see cref="Jpeg2000Header" />: the main header, then
///     every tile-part, whatever tile it belongs to and in whatever order the tiles come. A tile's markers take precedence
///     over the main header's (A.6); packet headers packed in a PPM marker go to the tile-parts in the order they come,
///     those of PPT markers to their tile.
/// </summary>
/// <remarks>
///     The length markers (TLM, PLM, PLT), comments (COM) and the component registration (CRG) say nothing the decoding needs,
///     and are skipped.
/// </remarks>
internal sealed class Jpeg2000CodestreamReader
{
    private const int Soc = 0xFF4F, SizMarker = 0xFF51, Cod = 0xFF52, Coc = 0xFF53, Qcd = 0xFF5C, Qcc = 0xFF5D, Rgn = 0xFF5E, Poc = 0xFF5F;
    private const int Ppm = 0xFF60, Ppt = 0xFF61, Sot = 0xFF90, Sod = 0xFF93, Eoc = 0xFFD9;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly long _maxPixels;
    private Jpeg2000Siz? _siz;
    private Jpeg2000TileState _main = new(0);
    private Jpeg2000TileState?[] _tiles = [];
    private readonly List<(int Index, ReadOnlyMemory<byte> Body)> _ppm = [];

    // The tile of each tile-part, in the order they come: PPM gives its headers in that order.
    private readonly List<int> _tileParts = [];

    private Jpeg2000CodestreamReader(ReadOnlyMemory<byte> data, long maxPixels)
    {
        _data = data;
        _maxPixels = maxPixels;
    }

    /// <summary>Reads <paramref name="codestream" />, refusing a grid of more than <paramref name="maxPixels" /> samples.</summary>
    /// <exception cref="ImageDecodeException">The codestream is malformed, past the limit, or uses what this decoder does not read.</exception>
    public static Jpeg2000Header Read(ReadOnlyMemory<byte> codestream, long maxPixels) => new Jpeg2000CodestreamReader(codestream, maxPixels).Read();

    private Jpeg2000Header Read()
    {
        var span = _data.Span;
        if (span.Length < 4 || BinaryPrimitives.ReadUInt16BigEndian(span) != Soc || BinaryPrimitives.ReadUInt16BigEndian(span[2..]) != SizMarker)
            throw new ImageDecodeException("JPEG 2000: the data does not start with SOC and SIZ.");

        var position = 2;
        while (true)
        {
            var marker = MarkerAt(position);
            if (marker == Sot)
                break;
            if (IsAlone(marker))
            {
                position += 2;
                continue;
            }

            var next = SegmentEnd(position);
            ReadMainMarker(marker, position, next);
            position = next;
        }

        var siz = _siz ?? throw new ImageDecodeException("JPEG 2000: the main header has no SIZ marker.");
        _ = _main.Cod ?? throw new ImageDecodeException("JPEG 2000: the main header has no COD marker.");
        _ = _main.Qcd ?? throw new ImageDecodeException("JPEG 2000: the main header has no QCD marker.");
        ReadTileParts(position);
        DistributePpm();

        var tiles = new Jpeg2000TileHeader?[_tiles.Length];
        for (var t = 0; t < tiles.Length; t++)
            tiles[t] = _tiles[t]?.Resolve(t, _main);
        return new Jpeg2000Header(siz, tiles);
    }

    private void ReadMainMarker(int marker, int position, int next)
    {
        var body = Body(position, next);
        if (marker == SizMarker)
        {
            _siz = Jpeg2000MarkerSegments.Siz(body, _maxPixels);
            _main = new Jpeg2000TileState(_siz.Components.Length);
            _tiles = new Jpeg2000TileState?[_siz.TilesAcross * _siz.TilesDown];
            return;
        }

        if (marker == Ppm)
        {
            if (body.Length < 1)
                throw new ImageDecodeException("JPEG 2000: a PPM marker is shorter than its fields.");
            _ppm.Add((body[0], Packed(position, next)));
            return;
        }

        ReadHeaderMarker(marker, body, _main);
    }

    // A marker either header may hold; a length marker, comment or registration says nothing to decode and is skipped.
    private void ReadHeaderMarker(int marker, ReadOnlySpan<byte> body, Jpeg2000TileState into)
    {
        if (marker is Cod or Coc or Qcd or Qcc or Rgn or Poc && _siz is null)
            throw new ImageDecodeException("JPEG 2000: a coding marker comes before SIZ.");
        var components = _siz?.Components.Length ?? 0;
        switch (marker)
        {
            case Cod:
                into.Cod = Jpeg2000MarkerSegments.Cod(body);
                break;
            case Coc:
                var (c, style) = Jpeg2000MarkerSegments.Coc(body, components);
                into.Coc[c] = style;
                break;
            case Qcd:
                into.Qcd = Jpeg2000MarkerSegments.Quantization(body);
                break;
            case Qcc:
                var (q, quantization) = Jpeg2000MarkerSegments.Qcc(body, components);
                into.Qcc[q] = quantization;
                break;
            case Rgn:
                var (r, shift) = Jpeg2000MarkerSegments.Rgn(body, components);
                into.Rgn[r] = shift;
                break;
            case Poc:
                into.Poc.AddRange(Jpeg2000MarkerSegments.Poc(body, components));
                break;
        }
    }

    private void ReadTileParts(int position)
    {
        while (position + 2 <= _data.Length && MarkerAt(position) == Sot)
        {
            var afterSot = SegmentEnd(position);
            var sot = Body(position, afterSot);
            if (sot.Length < 8)
                throw new ImageDecodeException("JPEG 2000: an SOT marker is shorter than its fields.");
            int index = BinaryPrimitives.ReadUInt16BigEndian(sot);
            if (index >= _tiles.Length)
                throw new ImageDecodeException($"JPEG 2000: a tile-part names tile {index}, and the image has {_tiles.Length}.");
            var tile = _tiles[index] ??= new Jpeg2000TileState(_siz!.Components.Length);
            var length = BinaryPrimitives.ReadUInt32BigEndian(sot[2..]);
            var end = length == 0 ? _data.Length : position + length;
            if (end > _data.Length || end < afterSot)
                end = _data.Length;

            var cursor = afterSot;
            while (true)
            {
                var marker = MarkerAt(cursor);
                if (marker == Sod)
                {
                    cursor += 2;
                    break;
                }

                if (IsAlone(marker))
                {
                    cursor += 2;
                    continue;
                }

                var next = SegmentEnd(cursor);
                var body = Body(cursor, next);
                if (marker == Ppt)
                {
                    if (body.Length < 1)
                        throw new ImageDecodeException("JPEG 2000: a PPT marker is shorter than its fields.");
                    tile.Ppt.Add((body[0], Packed(cursor, next)));
                }
                else
                {
                    ReadHeaderMarker(marker, body, tile);
                }

                cursor = next;
            }

            var dataEnd = (int)end;
            if (length == 0 && dataEnd - 2 >= cursor && MarkerAt(dataEnd - 2) == Eoc)
                dataEnd -= 2;
            tile.Parts.Add(_data[cursor..Math.Max(cursor, dataEnd)]);
            _tileParts.Add(index);
            position = (int)end;
        }
    }

    // A PPM marker's bodies, joined in the order of their index, are the headers of each tile-part in turn: Nppm bytes each,
    // after the four of Nppm itself (A.7.4).
    private void DistributePpm()
    {
        if (_ppm.Count == 0)
            return;
        var stream = Jpeg2000TileState.Join([.. _ppm.OrderBy(p => p.Index).Select(p => p.Body)]);
        var position = 0;
        foreach (var index in _tileParts)
        {
            if (position + 4 > stream.Length)
                break;
            var length = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(stream.Span[position..]), (uint)(stream.Length - position - 4));
            _tiles[index]!.Ppm.Add(stream.Slice(position + 4, length));
            position += 4 + length;
        }
    }

    private int MarkerAt(int position)
    {
        if (position + 2 > _data.Length)
            throw new ImageDecodeException("JPEG 2000: the codestream ends inside a header.");
        var marker = BinaryPrimitives.ReadUInt16BigEndian(_data.Span[position..]);
        if (marker >> 8 != 0xFF)
            throw new ImageDecodeException($"JPEG 2000: a marker was expected at byte {position}, and 0x{marker:X4} is not one.");
        return marker;
    }

    // 0xFF30 to 0xFF3F are reserved as markers with no segment after them (T.800 Table A.1): a reader skips the two bytes.
    private static bool IsAlone(int marker) => marker is >= 0xFF30 and <= 0xFF3F;

    // The end of the marker segment at position: where the next marker starts.
    private int SegmentEnd(int position)
    {
        if (position + 4 > _data.Length)
            throw new ImageDecodeException("JPEG 2000: the codestream ends inside a marker segment.");
        var length = BinaryPrimitives.ReadUInt16BigEndian(_data.Span[(position + 2)..]);
        if (length < 2 || position + 2 + length > _data.Length)
            throw new ImageDecodeException($"JPEG 2000: the marker segment at byte {position} runs past the end of the codestream.");
        return position + 2 + length;
    }

    // A marker segment's body, between its length field and the next marker.
    private ReadOnlySpan<byte> Body(int position, int end) => _data.Span[(position + 4)..end];

    // The packet headers of a PPM or PPT marker segment: its body past the index byte, a slice of the data, not a copy.
    private ReadOnlyMemory<byte> Packed(int position, int end) => _data[(position + 5)..end];
}
