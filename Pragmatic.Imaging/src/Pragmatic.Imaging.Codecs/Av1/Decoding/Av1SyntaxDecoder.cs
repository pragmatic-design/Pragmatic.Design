namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     Reads the syntax of one AV1 still picture, from its OBUs to each tile's blocks, and tells an
///     <see cref="IAv1SyntaxObserver" /> what it read. Malformed input is refused with an
///     <see cref="ImageDecodeException" />.
/// </summary>
internal static class Av1SyntaxDecoder
{
    public static void Decode(ReadOnlySpan<byte> obus, IAv1SyntaxObserver observer)
    {
        var read = Av1ObuReader.Read(obus);
        observer.Headers(read.Sequence, read.Frame);
        // The symbol decoder reads from an array; the tile ranges index the OBUs as given.
        new Av1TileDecoder(read.Sequence, read.Frame, observer).DecodeTiles(obus.ToArray(), read);
    }
}
