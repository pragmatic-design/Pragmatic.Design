using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     Reads the markers of a J2K codestream (T.800 Annex A) into a <see cref="Jpeg2000Header" />: the main header, then
///     each tile-part header and its packet data. A tile-part's COD, COC, QCD and QCC take precedence over the main
///     header's, and a COC or QCC over the COD or QCD beside it (A.6).
/// </summary>
/// <remarks>
///     One tile in layer-resolution-component-position order is what this decoder reads; a codestream with more tiles,
///     another progression, progression changes (POC), regions of interest (RGN) or packed packet headers (PPM, PPT) is
///     refused by name rather than decoded wrongly.
/// </remarks>
internal sealed class Jpeg2000CodestreamReader
{
    private const int Soc = 0xFF4F, SizMarker = 0xFF51, Cod = 0xFF52, Coc = 0xFF53, Qcd = 0xFF5C, Qcc = 0xFF5D, Rgn = 0xFF5E, Poc = 0xFF5F;
    private const int Ppm = 0xFF60, Ppt = 0xFF61, Sot = 0xFF90, Sod = 0xFF93, Eoc = 0xFFD9;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly long _maxPixels;
    private Jpeg2000Siz? _siz;
    private (int Scod, int Progression, int Layers, int Mct, Jpeg2000CodingStyle Style)? _cod, _tileCod;
    private Jpeg2000CodingStyle?[] _coc = [], _tileCoc = [];
    private Jpeg2000Quantization? _qcd, _tileQcd;
    private Jpeg2000Quantization?[] _qcc = [], _tileQcc = [];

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
            var next = SegmentEnd(position);
            ReadMainMarker(marker, Body(position, next));
            position = next;
        }

        var siz = _siz ?? throw new ImageDecodeException("JPEG 2000: the main header has no SIZ marker.");
        _ = _cod ?? throw new ImageDecodeException("JPEG 2000: the main header has no COD marker.");
        _ = _qcd ?? throw new ImageDecodeException("JPEG 2000: the main header has no QCD marker.");
        var tileData = ReadTileParts(position);
        var cod = _tileCod ?? _cod.Value;
        if (cod.Progression != 0)
            throw new ImageDecodeException($"JPEG 2000: progression order {cod.Progression} is not read yet; this decoder reads layer-resolution-component-position.");

        var components = siz.Components.Length;
        var styles = new Jpeg2000CodingStyle[components];
        var quantizations = new Jpeg2000Quantization[components];
        for (var c = 0; c < components; c++)
        {
            styles[c] = _tileCoc[c] ?? _tileCod?.Style ?? _coc[c] ?? _cod.Value.Style;
            quantizations[c] = _tileQcc[c] ?? _tileQcd ?? _qcc[c] ?? _qcd;
        }

        return new Jpeg2000Header(siz, cod.Progression, cod.Layers, cod.Mct != 0 && components >= 3, (cod.Scod & 2) != 0, (cod.Scod & 4) != 0,
            styles, quantizations, tileData);
    }

    private void ReadMainMarker(int marker, ReadOnlySpan<byte> body)
    {
        switch (marker)
        {
            case SizMarker:
                ReadSiz(body);
                break;
            case Cod:
                _cod = ReadCod(body);
                break;
            case Coc:
                ReadCoc(body, _coc);
                break;
            case Qcd:
                _qcd = ReadQuantization(body);
                break;
            case Qcc:
                ReadQcc(body, _qcc);
                break;
            default:
                RefuseUnread(marker);
                break;
        }
    }

    private ReadOnlyMemory<byte> ReadTileParts(int position)
    {
        var parts = new List<ReadOnlyMemory<byte>>();
        var siz = _siz!;
        if (siz.TilesAcross * siz.TilesDown != 1)
            throw new ImageDecodeException($"JPEG 2000: the image has {siz.TilesAcross} x {siz.TilesDown} tiles, and this decoder reads one tile yet.");

        while (position + 2 <= _data.Length && MarkerAt(position) == Sot)
        {
            var afterSot = SegmentEnd(position);
            var sot = Body(position, afterSot);
            if (sot.Length < 8)
                throw new ImageDecodeException("JPEG 2000: an SOT marker is shorter than its fields.");
            if (BinaryPrimitives.ReadUInt16BigEndian(sot) != 0)
                throw new ImageDecodeException("JPEG 2000: a tile-part names a tile the image does not have.");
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

                var next = SegmentEnd(cursor);
                ReadTileMarker(marker, Body(cursor, next));
                cursor = next;
            }

            var dataEnd = (int)end;
            if (length == 0 && dataEnd - 2 >= cursor && MarkerAt(dataEnd - 2) == Eoc)
                dataEnd -= 2;
            parts.Add(_data[cursor..Math.Max(cursor, dataEnd)]);
            position = (int)end;
        }

        if (parts.Count == 1)
            return parts[0];
        var joined = new byte[parts.Sum(p => p.Length)];
        var offset = 0;
        foreach (var part in parts)
        {
            part.Span.CopyTo(joined.AsSpan(offset));
            offset += part.Length;
        }

        return joined;
    }

    private void ReadTileMarker(int marker, ReadOnlySpan<byte> body)
    {
        switch (marker)
        {
            case Cod:
                _tileCod = ReadCod(body);
                break;
            case Coc:
                ReadCoc(body, _tileCoc);
                break;
            case Qcd:
                _tileQcd = ReadQuantization(body);
                break;
            case Qcc:
                ReadQcc(body, _tileQcc);
                break;
            default:
                RefuseUnread(marker);
                break;
        }
    }

    private static void RefuseUnread(int marker)
    {
        var name = marker switch
        {
            Poc => "progression order changes (POC)",
            Rgn => "regions of interest (RGN)",
            Ppm or Ppt => "packed packet headers (PPM, PPT)",
            _ => null,
        };
        if (name is not null)
            throw new ImageDecodeException($"JPEG 2000: the codestream uses {name}, which this decoder does not read yet.");
    }

    private void ReadSiz(ReadOnlySpan<byte> body)
    {
        // Rsiz, Xsiz, Ysiz, XOsiz, YOsiz, XTsiz, YTsiz, XTOsiz, YTOsiz, Csiz, then three bytes per component (Table A.9).
        if (body.Length < 36)
            throw new ImageDecodeException("JPEG 2000: the SIZ marker is shorter than its fields.");
        var count = BinaryPrimitives.ReadUInt16BigEndian(body[34..]);
        if (count == 0 || count > 16384 || body.Length < 36 + 3 * count)
            throw new ImageDecodeException($"JPEG 2000: the SIZ marker declares {count} components and holds fewer.");

        var components = new Jpeg2000ComponentInfo[count];
        for (var c = 0; c < count; c++)
        {
            var ssiz = body[36 + 3 * c];
            var precision = (ssiz & 0x7F) + 1;
            int dx = body[37 + 3 * c], dy = body[38 + 3 * c];
            if (precision > 30 || dx == 0 || dy == 0)
                throw new ImageDecodeException($"JPEG 2000: component {c} has a precision of {precision} bits or a subsampling of {dx} x {dy}, which this decoder does not read.");
            components[c] = new Jpeg2000ComponentInfo(precision, (ssiz & 0x80) != 0, dx, dy);
        }

        var siz = new Jpeg2000Siz(U32(body, 10), U32(body, 14), U32(body, 2), U32(body, 6), U32(body, 18), U32(body, 22), U32(body, 26),
            U32(body, 30), components);
        if (siz.X0 >= siz.X1 || siz.Y0 >= siz.Y1 || siz.TileWidth == 0 || siz.TileHeight == 0 || siz.TileX0 > siz.X0 || siz.TileY0 > siz.Y0
            || siz.TileX0 + siz.TileWidth <= siz.X0 || siz.TileY0 + siz.TileHeight <= siz.Y0)
            throw new ImageDecodeException("JPEG 2000: the SIZ marker declares a grid or tiling that is not one.");

        long samples = 0;
        foreach (var component in components)
        {
            var width = Jpeg2000Siz.CeilDiv(siz.X1, component.Dx) - Jpeg2000Siz.CeilDiv(siz.X0, component.Dx);
            var height = Jpeg2000Siz.CeilDiv(siz.Y1, component.Dy) - Jpeg2000Siz.CeilDiv(siz.Y0, component.Dy);
            if (width > int.MaxValue || height > int.MaxValue || width * height > _maxPixels - samples)
                throw new ImageDecodeException($"JPEG 2000: the components add up to more than the limit of {_maxPixels} samples.");
            samples += width * height;
        }

        _siz = siz;
        _coc = new Jpeg2000CodingStyle?[count];
        _tileCoc = new Jpeg2000CodingStyle?[count];
        _qcc = new Jpeg2000Quantization?[count];
        _tileQcc = new Jpeg2000Quantization?[count];
    }

    private static (int, int, int, int, Jpeg2000CodingStyle) ReadCod(ReadOnlySpan<byte> body)
    {
        if (body.Length < 5)
            throw new ImageDecodeException("JPEG 2000: the COD marker is shorter than its fields.");
        var scod = body[0];
        var layers = BinaryPrimitives.ReadUInt16BigEndian(body[2..]);
        if (layers == 0)
            throw new ImageDecodeException("JPEG 2000: the COD marker declares no quality layers.");
        return (scod, body[1], layers, body[4], ReadStyle(body[5..], (scod & 1) != 0));
    }

    private void ReadCoc(ReadOnlySpan<byte> body, Jpeg2000CodingStyle?[] into)
    {
        var (component, size) = ComponentIndex(body);
        var rest = body[size..];
        if (rest.Length < 1)
            throw new ImageDecodeException("JPEG 2000: the COC marker is shorter than its fields.");
        into[component] = ReadStyle(rest[1..], (rest[0] & 1) != 0);
    }

    private static Jpeg2000CodingStyle ReadStyle(ReadOnlySpan<byte> body, bool definesPrecincts)
    {
        if (body.Length < 5)
            throw new ImageDecodeException("JPEG 2000: a coding style is shorter than its fields.");
        int levels = body[0], width = body[1] + 2, height = body[2] + 2, transform = body[4];
        if (levels > 32 || width > 10 || height > 10 || width + height > 12)
            throw new ImageDecodeException($"JPEG 2000: a coding style declares {levels} levels or code-blocks of 2^{width} x 2^{height}, past what T.800 allows.");
        if (transform > 1)
            throw new ImageDecodeException($"JPEG 2000: wavelet {transform} is not one of T.800's two.");

        var precincts = new byte[levels + 1];
        if (definesPrecincts)
        {
            if (body.Length < 5 + levels + 1)
                throw new ImageDecodeException("JPEG 2000: a coding style lists fewer precinct sizes than it has resolutions.");
            body.Slice(5, levels + 1).CopyTo(precincts);
        }
        else
        {
            precincts.AsSpan().Fill(0xFF);
        }

        return new Jpeg2000CodingStyle(levels, width, height, body[3], transform == 1, precincts);
    }

    private void ReadQcc(ReadOnlySpan<byte> body, Jpeg2000Quantization?[] into)
    {
        var (component, size) = ComponentIndex(body);
        into[component] = ReadQuantization(body[size..]);
    }

    private static Jpeg2000Quantization ReadQuantization(ReadOnlySpan<byte> body)
    {
        if (body.Length < 2)
            throw new ImageDecodeException("JPEG 2000: a quantization marker is shorter than its fields.");
        int style = body[0] & 0x1F, guard = body[0] >> 5;
        var values = body[1..];
        int[] exponents, mantissas;
        switch (style)
        {
            case Jpeg2000Quantization.None:
                exponents = new int[values.Length];
                mantissas = new int[values.Length];
                for (var i = 0; i < values.Length; i++)
                    exponents[i] = values[i] >> 3;
                break;
            case Jpeg2000Quantization.ScalarDerived:
            case Jpeg2000Quantization.ScalarExpounded:
                var count = style == Jpeg2000Quantization.ScalarDerived ? 1 : values.Length / 2;
                if (count == 0 || values.Length < 2 * count)
                    throw new ImageDecodeException("JPEG 2000: a quantization marker lists no step size.");
                exponents = new int[count];
                mantissas = new int[count];
                for (var i = 0; i < count; i++)
                {
                    var value = BinaryPrimitives.ReadUInt16BigEndian(values[(2 * i)..]);
                    exponents[i] = value >> 11;
                    mantissas[i] = value & 0x7FF;
                }

                break;
            default:
                throw new ImageDecodeException($"JPEG 2000: quantization style {style} is not one of T.800's three.");
        }

        return new Jpeg2000Quantization(style, guard, exponents, mantissas);
    }

    // The component a COC or QCC names, and how many bytes the name takes: two when the image has 257 components or more.
    private (int Component, int Size) ComponentIndex(ReadOnlySpan<byte> body)
    {
        var count = _siz?.Components.Length ?? throw new ImageDecodeException("JPEG 2000: a COC or QCC marker comes before SIZ.");
        var size = count >= 257 ? 2 : 1;
        if (body.Length < size)
            throw new ImageDecodeException("JPEG 2000: a COC or QCC marker is shorter than its fields.");
        var component = size == 2 ? BinaryPrimitives.ReadUInt16BigEndian(body) : body[0];
        if (component >= count)
            throw new ImageDecodeException($"JPEG 2000: a COC or QCC marker names component {component} of {count}.");
        return (component, size);
    }

    private static long U32(ReadOnlySpan<byte> body, int offset) => BinaryPrimitives.ReadUInt32BigEndian(body[offset..]);

    private int MarkerAt(int position)
    {
        if (position + 2 > _data.Length)
            throw new ImageDecodeException("JPEG 2000: the codestream ends inside a header.");
        var marker = BinaryPrimitives.ReadUInt16BigEndian(_data.Span[position..]);
        if (marker >> 8 != 0xFF)
            throw new ImageDecodeException($"JPEG 2000: a marker was expected at byte {position}, and 0x{marker:X4} is not one.");
        return marker;
    }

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
}
