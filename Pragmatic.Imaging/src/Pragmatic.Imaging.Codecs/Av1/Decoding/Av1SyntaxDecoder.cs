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

    /// <summary>
    ///     Decodes the picture up to its loop filters: the frame libaom holds before deblocking, CDEF, loop restoration and
    ///     super-resolution. Only 8-bit pictures so far.
    /// </summary>
    public static Av1Frame Reconstruct(ReadOnlySpan<byte> obus, IAv1SyntaxObserver observer)
    {
        var read = Av1ObuReader.Read(obus);
        var sequence = read.Sequence;
        var frame = read.Frame;
        if (sequence.BitDepth != 8)
            throw new ImageDecodeException($"Reconstructing a {sequence.BitDepth}-bit AV1 picture is not supported yet.");
        observer.Headers(sequence, frame);
        var picture = new Av1Frame(
            frame.Width, frame.Height, sequence.Planes, sequence.SubsamplingX, sequence.SubsamplingY, sequence.SuperblockSize);
        new Av1TileDecoder(sequence, frame, observer, picture).DecodeTiles(obus.ToArray(), read);
        return picture;
    }
}
