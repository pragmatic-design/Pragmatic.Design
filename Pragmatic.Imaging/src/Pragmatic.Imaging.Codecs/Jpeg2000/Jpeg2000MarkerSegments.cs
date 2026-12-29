using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The bodies of the marker segments a JPEG 2000 header holds (T.800 A.5, A.6), each read into what it says: SIZ, COD,
///     COC, QCD, QCC, RGN and POC. A body shorter than its fields, or a value T.800 does not allow, is an error that says so.
/// </summary>
internal static class Jpeg2000MarkerSegments
{
    /// <summary>The 65,535 tiles a tile-part can name (Isot).</summary>
    public const int MaxTiles = 65535;

    /// <summary>The SIZ marker (Table A.9), refusing components whose samples add up to more than <paramref name="maxPixels" />.</summary>
    public static Jpeg2000Siz Siz(ReadOnlySpan<byte> body, long maxPixels)
    {
        // Rsiz, Xsiz, Ysiz, XOsiz, YOsiz, XTsiz, YTsiz, XTOsiz, YTOsiz, Csiz, then three bytes per component.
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
            if (width > int.MaxValue || height > int.MaxValue || width * height > maxPixels - samples)
                throw new ImageDecodeException($"JPEG 2000: the components add up to more than the limit of {maxPixels} samples.");
            samples += width * height;
        }

        if (siz.TilesAcross * siz.TilesDown > MaxTiles)
            throw new ImageDecodeException($"JPEG 2000: the SIZ marker declares {siz.TilesAcross} x {siz.TilesDown} tiles, more than the {MaxTiles} a tile-part can name.");
        return siz;
    }

    /// <summary>The COD marker (Table A.12).</summary>
    public static Jpeg2000Cod Cod(ReadOnlySpan<byte> body)
    {
        if (body.Length < 5)
            throw new ImageDecodeException("JPEG 2000: the COD marker is shorter than its fields.");
        var scod = body[0];
        var layers = BinaryPrimitives.ReadUInt16BigEndian(body[2..]);
        if (layers == 0)
            throw new ImageDecodeException("JPEG 2000: the COD marker declares no quality layers.");
        if (body[1] > Jpeg2000ProgressionChange.Cprl)
            throw new ImageDecodeException($"JPEG 2000: progression order {body[1]} is not one of T.800's five.");
        return new Jpeg2000Cod(scod, body[1], layers, body[4], Style(body[5..], (scod & 1) != 0));
    }

    /// <summary>The COC marker (Table A.21): the component it names and the coding style it gives that component.</summary>
    public static (int Component, Jpeg2000CodingStyle Style) Coc(ReadOnlySpan<byte> body, int components)
    {
        var (component, size) = ComponentIndex(body, components, "COC");
        var rest = body[size..];
        if (rest.Length < 1)
            throw new ImageDecodeException("JPEG 2000: the COC marker is shorter than its fields.");
        return (component, Style(rest[1..], (rest[0] & 1) != 0));
    }

    /// <summary>The QCC marker (Table A.31): the component it names and its quantization.</summary>
    public static (int Component, Jpeg2000Quantization Quantization) Qcc(ReadOnlySpan<byte> body, int components)
    {
        var (component, size) = ComponentIndex(body, components, "QCC");
        return (component, Quantization(body[size..]));
    }

    /// <summary>The RGN marker (Table A.25): the component it names and the bit-planes its region of interest is shifted by.</summary>
    public static (int Component, int Shift) Rgn(ReadOnlySpan<byte> body, int components)
    {
        var (component, size) = ComponentIndex(body, components, "RGN");
        if (body.Length < size + 2)
            throw new ImageDecodeException("JPEG 2000: the RGN marker is shorter than its fields.");
        if (body[size] != 0)
            throw new ImageDecodeException($"JPEG 2000: region of interest style {body[size]} is not the implicit one T.800 defines.");
        return (component, body[size + 1]);
    }

    /// <summary>The POC marker (Table A.32): its progressions, each bounded to what the image has.</summary>
    public static Jpeg2000ProgressionChange[] Poc(ReadOnlySpan<byte> body, int components)
    {
        var wide = components >= 257;
        var size = wide ? 9 : 7;
        if (body.Length == 0 || body.Length % size != 0)
            throw new ImageDecodeException("JPEG 2000: the POC marker does not hold whole progressions.");
        var changes = new Jpeg2000ProgressionChange[body.Length / size];
        for (var i = 0; i < changes.Length; i++)
        {
            var entry = body.Slice(i * size, size);
            var componentStart = wide ? BinaryPrimitives.ReadUInt16BigEndian(entry[1..]) : entry[1];
            var at = wide ? 3 : 2;
            var layerEnd = BinaryPrimitives.ReadUInt16BigEndian(entry[at..]);
            var resolutionEnd = entry[at + 2];
            int componentEnd = wide ? BinaryPrimitives.ReadUInt16BigEndian(entry[(at + 3)..]) : entry[at + 3];
            // A component end of 0 is 256, or 16,384 with two-byte indices: every component (Table A.32).
            if (componentEnd == 0)
                componentEnd = wide ? 16384 : 256;
            var order = entry[size - 1];
            if (order > Jpeg2000ProgressionChange.Cprl)
                throw new ImageDecodeException($"JPEG 2000: a POC marker names progression order {order}, not one of T.800's five.");
            changes[i] = new Jpeg2000ProgressionChange(entry[0], componentStart, layerEnd, resolutionEnd, Math.Min(componentEnd, components), order);
        }

        return changes;
    }

    /// <summary>The QCD marker (Table A.27), or the quantization of a QCC after its component.</summary>
    public static Jpeg2000Quantization Quantization(ReadOnlySpan<byte> body)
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

    private static Jpeg2000CodingStyle Style(ReadOnlySpan<byte> body, bool definesPrecincts)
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
            // Only the lowest resolution may have precincts of one sample across or down (A.6.1).
            for (var r = 1; r <= levels; r++)
            {
                if ((precincts[r] & 0x0F) == 0 || precincts[r] >> 4 == 0)
                    throw new ImageDecodeException($"JPEG 2000: resolution {r} has precincts one sample across or down, which T.800 allows only at the lowest.");
            }
        }
        else
        {
            precincts.AsSpan().Fill(0xFF);
        }

        return new Jpeg2000CodingStyle(levels, width, height, body[3], transform == 1, precincts);
    }

    // The component a COC, QCC or RGN names, and how many bytes the name takes: two when the image has 257 components or more.
    private static (int Component, int Size) ComponentIndex(ReadOnlySpan<byte> body, int components, string marker)
    {
        var size = components >= 257 ? 2 : 1;
        if (body.Length < size)
            throw new ImageDecodeException($"JPEG 2000: the {marker} marker is shorter than its fields.");
        var component = size == 2 ? BinaryPrimitives.ReadUInt16BigEndian(body) : body[0];
        if (component >= components)
            throw new ImageDecodeException($"JPEG 2000: the {marker} marker names component {component} of {components}.");
        return (component, size);
    }

    private static long U32(ReadOnlySpan<byte> body, int offset) => BinaryPrimitives.ReadUInt32BigEndian(body[offset..]);
}
