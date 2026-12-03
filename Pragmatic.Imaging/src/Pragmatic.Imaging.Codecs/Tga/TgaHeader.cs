using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Tga;

/// <summary>
///     The 18-byte header of a Truevision TGA file, and what follows it: the image ID, then the colour map, then the
///     pixels. A TGA has no signature, so a header is accepted only when every field holds a value the format defines.
/// </summary>
internal readonly record struct TgaHeader
{
    public const int Size = 18;

    /// <summary>1 colour-mapped, 2 true colour, 3 grey; the run-length variant adds 8.</summary>
    public int ImageType { get; private init; }

    public bool RunLength => ImageType >= 9;

    public int Kind => ImageType & 7;

    public int MapFirst { get; private init; }

    public int MapLength { get; private init; }

    public int MapDepth { get; private init; }

    public int Width { get; private init; }

    public int Height { get; private init; }

    public int Depth { get; private init; }

    /// <summary>The descriptor's alpha bits: how many bits of a pixel are alpha.</summary>
    public int AlphaBits { get; private init; }

    /// <summary>Whether the first row stored is the top one; otherwise the bottom one.</summary>
    public bool TopDown { get; private init; }

    /// <summary>Whether each row is stored right to left.</summary>
    public bool RightToLeft { get; private init; }

    public int MapOffset { get; private init; }

    public int DataOffset { get; private init; }

    /// <summary>Bytes a colour-map entry takes.</summary>
    public int MapEntryBytes => (MapDepth + 7) / 8;

    /// <summary>Bytes a pixel takes in the file.</summary>
    public int PixelBytes => (Depth + 7) / 8;

    /// <summary>Whether the bytes start like a TGA header: every field in the range the format defines.</summary>
    public static bool Plausible(ReadOnlySpan<byte> data) => data.Length >= Size && Problem(data) is null;

    /// <exception cref="ImageDecodeException">The bytes are not a TGA header this decoder reads.</exception>
    public static TgaHeader Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < Size)
            throw new ImageDecodeException("TGA: the header is truncated.");
        if (Problem(data) is { } problem)
            throw new ImageDecodeException("TGA: " + problem);
        var header = new TgaHeader
        {
            ImageType = data[2],
            MapFirst = BinaryPrimitives.ReadUInt16LittleEndian(data[3..]),
            MapLength = BinaryPrimitives.ReadUInt16LittleEndian(data[5..]),
            MapDepth = data[7],
            Width = BinaryPrimitives.ReadUInt16LittleEndian(data[12..]),
            Height = BinaryPrimitives.ReadUInt16LittleEndian(data[14..]),
            Depth = data[16],
            AlphaBits = data[17] & 0x0F,
            TopDown = (data[17] & 0x20) != 0,
            RightToLeft = (data[17] & 0x10) != 0,
            MapOffset = Size + data[0],
        };
        var mapBytes = data[1] == 1 ? header.MapLength * header.MapEntryBytes : 0;
        return header with { DataOffset = header.MapOffset + mapBytes };
    }

    // What makes the header one this decoder does not read, or null.
    private static string? Problem(ReadOnlySpan<byte> data)
    {
        var mapType = data[1];
        var imageType = data[2];
        var mapLength = BinaryPrimitives.ReadUInt16LittleEndian(data[5..]);
        var mapDepth = data[7];
        var width = BinaryPrimitives.ReadUInt16LittleEndian(data[12..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(data[14..]);
        var depth = data[16];
        if (mapType > 1)
            return $"colour map type {mapType} is neither 0 nor 1.";
        if (imageType is not (1 or 2 or 3 or 9 or 10 or 11))
            return $"image type {imageType} is not one this decoder reads.";
        if (width == 0 || height == 0)
            return "the image has no pixels.";
        if ((data[17] & 0xC0) != 0)
            return "the descriptor's two top bits are not zero.";
        if (mapType == 1 && (mapLength == 0 || mapDepth is not (15 or 16 or 24 or 32)))
            return $"a colour map of {mapLength} entries of {mapDepth} bits is not one this decoder reads.";
        return (imageType & 7) switch
        {
            1 when mapType != 1 => "a colour-mapped image has no colour map.",
            1 when depth is not (8 or 16) => $"a colour-mapped image of {depth} bits an index is not one this decoder reads.",
            2 when depth is not (15 or 16 or 24 or 32) => $"a true-colour image of {depth} bits is not one this decoder reads.",
            3 when depth is not (8 or 16) => $"a grey image of {depth} bits is not one this decoder reads.",
            _ => null,
        };
    }
}
