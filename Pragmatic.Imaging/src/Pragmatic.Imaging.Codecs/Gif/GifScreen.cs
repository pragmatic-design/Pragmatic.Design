namespace Pragmatic.Imaging.Codecs.Gif;

/// <summary>A GIF's logical screen: its size, its global colour table if any, and where the blocks after them start.</summary>
internal readonly record struct GifScreen(int Width, int Height, int PaletteStart, int PaletteLength, int FramesStart)
{
    private const int End = 13;

    /// <exception cref="ImageDecodeException">The bytes are not a GIF, or end inside the screen or its colour table.</exception>
    public static GifScreen Read(ReadOnlySpan<byte> data)
    {
        var (width, height) = GifHeader.Identify(data);
        var flags = data[10];
        if ((flags & 0x80) == 0)
            return new GifScreen(width, height, 0, 0, End);
        var length = 3 << ((flags & 7) + 1);
        if (data.Length < End + length)
            throw GifHeader.Ended();
        return new GifScreen(width, height, End, length, End + length);
    }
}
