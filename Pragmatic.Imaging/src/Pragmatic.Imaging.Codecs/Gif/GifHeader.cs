using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Gif;

/// <summary>
///     A GIF up to a frame's image data, read the way the gif crate reads it for the native library: the signature, the
///     logical screen and its colour table, the extensions before the frame, and the frame's descriptor and colour table.
///     An unknown block or extension is an error, and so is a graphic control extension whose data is not four bytes, a
///     frame with no colour table, a minimum code size outside 1 to 11, and a file that ends before the frame's data
///     starts. <see cref="Read" /> reads the first frame; <see cref="Next" /> each one after the position it is given.
/// </summary>
internal readonly record struct GifHeader
{
    private const int ScreenEnd = 13;

    public int Width { get; private init; }

    public int Height { get; private init; }

    public int FrameLeft { get; private init; }

    public int FrameTop { get; private init; }

    public int FrameWidth { get; private init; }

    public int FrameHeight { get; private init; }

    public bool Interlaced { get; private init; }

    /// <summary>The palette index that is transparent, or -1.</summary>
    public int Transparent { get; private init; }

    /// <summary>The graphic control extension's disposal method, 0 to 7; 0 when the frame has none.</summary>
    public int Disposal { get; private init; }

    /// <summary>The graphic control extension's delay, in hundredths of a second; 0 when the frame has none.</summary>
    public int Delay { get; private init; }

    /// <summary>Where the frame's colour table is, local or global, and its length in bytes.</summary>
    public int PaletteStart { get; private init; }

    public int PaletteLength { get; private init; }

    public int MinimumCodeSize { get; private init; }

    /// <summary>Where the frame's first data sub-block starts.</summary>
    public int DataStart { get; private init; }

    public static bool HasSignature(ReadOnlySpan<byte> data) =>
        data.Length >= 6 && (data[..6].SequenceEqual("GIF87a"u8) || data[..6].SequenceEqual("GIF89a"u8));

    /// <summary>The logical screen's size alone, which is the image's.</summary>
    public static (int Width, int Height) Identify(ReadOnlySpan<byte> data)
    {
        if (!HasSignature(data))
            throw new ImageDecodeException("GIF: the file has no GIF87a or GIF89a signature.");
        if (data.Length < ScreenEnd)
            throw Ended();
        return (BinaryPrimitives.ReadUInt16LittleEndian(data[6..]), BinaryPrimitives.ReadUInt16LittleEndian(data[8..]));
    }

    /// <exception cref="ImageDecodeException">The bytes are not a GIF this decoder reads.</exception>
    public static GifHeader Read(ReadOnlySpan<byte> data)
    {
        var screen = GifScreen.Read(data);
        var position = screen.FramesStart;
        int? loop = null;
        return Next(data, ref position, screen, ref loop) ?? throw new ImageDecodeException("GIF: the file has no image.");
    }

    /// <summary>
    ///     The frame whose blocks start at <paramref name="position" />, the extensions before it included; null at the
    ///     trailer. <paramref name="position" /> is left at the frame's first data sub-block, or past the trailer. A
    ///     NETSCAPE2.0 or ANIMEXTS1.0 application extension on the way sets <paramref name="loop" />.
    /// </summary>
    /// <exception cref="ImageDecodeException">The blocks are not ones this decoder reads, or end before the frame's data.</exception>
    public static GifHeader? Next(ReadOnlySpan<byte> data, ref int position, in GifScreen screen, ref int? loop)
    {
        var control = new Control(-1, 0, 0);
        while (true)
        {
            if (position >= data.Length)
                throw Ended();
            var block = data[position++];
            switch (block)
            {
                case 0x21:
                    Extension(data, ref position, ref control, ref loop);
                    continue;
                case 0x2C:
                    return Frame(data, ref position, screen, control);
                case 0x3B:
                    return null;
                default:
                    throw new ImageDecodeException($"GIF: an unknown block 0x{block:X2}.");
            }
        }
    }

    // An extension's sub-blocks: a graphic control extension's last one sets the next frame's transparency, disposal and
    // delay, and a looping application extension's second one the loop count.
    private static void Extension(ReadOnlySpan<byte> data, ref int position, ref Control control, ref int? loop)
    {
        if (position >= data.Length)
            throw Ended();
        var label = data[position++];
        if (label is not (0x01 or 0xF9 or 0xFE or 0xFF))
            throw new ImageDecodeException($"GIF: an unknown extension 0x{label:X2}.");
        var first = ReadOnlySpan<byte>.Empty;
        var last = ReadOnlySpan<byte>.Empty;
        var count = 0;
        var looping = false;
        while (true)
        {
            if (position >= data.Length)
                throw Ended();
            int length = data[position++];
            if (length == 0)
                break;
            if (data.Length < position + length)
                throw Ended();
            last = data.Slice(position, length);
            if (count == 0)
                first = last;
            else if (count == 1 && looping && last.Length == 3 && last[0] == 1)
                loop = BinaryPrimitives.ReadUInt16LittleEndian(last[1..]);
            looping |= count == 0 && label == 0xFF && (first.SequenceEqual("NETSCAPE2.0"u8) || first.SequenceEqual("ANIMEXTS1.0"u8));
            count++;
            position += length;
        }

        if (label != 0xF9)
            return;
        if (last.Length != 4)
            throw new ImageDecodeException("GIF: a graphic control extension is not four bytes long.");
        control = new Control((last[0] & 1) != 0 ? last[3] : -1, (last[0] >> 2) & 7, BinaryPrimitives.ReadUInt16LittleEndian(last[1..]));
    }

    private static GifHeader Frame(ReadOnlySpan<byte> data, ref int position, in GifScreen screen, Control control)
    {
        if (data.Length < position + 9)
            throw Ended();
        var descriptor = data.Slice(position, 9);
        position += 9;
        var flags = descriptor[8];
        int paletteStart = screen.PaletteStart, paletteLength = screen.PaletteLength;
        if ((flags & 0x80) != 0)
        {
            paletteLength = 3 << ((flags & 7) + 1);
            if (data.Length < position + paletteLength)
                throw Ended();
            paletteStart = position;
            position += paletteLength;
        }

        if (position >= data.Length)
            throw Ended();
        int minimumCodeSize = data[position++];
        if (minimumCodeSize is < 1 or > 11)
            throw new ImageDecodeException($"GIF: a minimum code size of {minimumCodeSize} is invalid.");
        if (paletteLength == 0)
            throw new ImageDecodeException("GIF: the frame has no colour table.");

        return new GifHeader
        {
            Width = screen.Width,
            Height = screen.Height,
            FrameLeft = BinaryPrimitives.ReadUInt16LittleEndian(descriptor),
            FrameTop = BinaryPrimitives.ReadUInt16LittleEndian(descriptor[2..]),
            FrameWidth = BinaryPrimitives.ReadUInt16LittleEndian(descriptor[4..]),
            FrameHeight = BinaryPrimitives.ReadUInt16LittleEndian(descriptor[6..]),
            Interlaced = (flags & 0x40) != 0,
            Transparent = control.Transparent,
            Disposal = control.Disposal,
            Delay = control.Delay,
            PaletteStart = paletteStart,
            PaletteLength = paletteLength,
            MinimumCodeSize = minimumCodeSize,
            DataStart = position,
        };
    }

    internal static ImageDecodeException Ended() => new("GIF: the file ends before the image data.");

    private readonly record struct Control(int Transparent, int Disposal, int Delay);
}
