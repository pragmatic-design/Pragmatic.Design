namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     Decodes an 8-bit AV1 still picture one stage at a time, in libaom's order: the tiles reconstruct the frame, then
///     the deblocking filter, CDEF, superres and loop restoration each change it. The stages are separate so that each
///     can be compared with libaom's frame after it.
/// </summary>
internal sealed class Av1FrameDecoder
{
    private readonly Av1SequenceHeader _sequence;
    private readonly Av1FrameHeader _frame;
    private readonly Av1ModeInfo?[] _grid;
    private readonly int[]?[] _restorationUnits;

    /// <summary>The deblocked frame, which loop restoration reads between its stripes; once CDEF runs, a copy.</summary>
    private Av1Frame? _deblocked;

    private Av1FrameDecoder(Av1SequenceHeader sequence, Av1FrameHeader frame, Av1TileDecoder tiles, Av1Frame picture)
    {
        _sequence = sequence;
        _frame = frame;
        _grid = tiles.Grid;
        _restorationUnits = tiles.RestorationUnits;
        Picture = picture;
    }

    /// <summary>The frame as the stages run so far have left it.</summary>
    public Av1Frame Picture { get; private set; }

    /// <summary>The sequence header: the picture's subsampling and the colour its stream declares.</summary>
    public Av1SequenceHeader Sequence => _sequence;

    /// <summary>The frame header: whether the stream asks for film grain.</summary>
    public Av1FrameHeader Frame => _frame;

    /// <summary>Reads the picture's tiles and reconstructs the frame before its loop filters.</summary>
    public static Av1FrameDecoder Reconstruct(ReadOnlySpan<byte> obus, IAv1SyntaxObserver observer)
    {
        var read = Av1ObuReader.Read(obus);
        var sequence = read.Sequence;
        var frame = read.Frame;
        if (sequence.BitDepth != 8)
            throw new ImageDecodeException($"Reconstructing a {sequence.BitDepth}-bit AV1 picture is not supported yet.");
        observer.Headers(sequence, frame);
        var picture = new Av1Frame(
            frame.Width, frame.Height, sequence.Planes, sequence.SubsamplingX, sequence.SubsamplingY, sequence.SuperblockSize);
        var tiles = new Av1TileDecoder(sequence, frame, observer, picture);
        // The symbol decoder reads from an array; the tile ranges index the OBUs as given.
        tiles.DecodeTiles(obus.ToArray(), read);
        return new Av1FrameDecoder(sequence, frame, tiles, picture);
    }

    /// <summary>Every stage, in order: the decoded picture.</summary>
    public Av1Frame Decode()
    {
        Deblock();
        Cdef();
        Superres();
        Restore();
        return Picture;
    }

    /// <summary>The deblocking loop filter.</summary>
    public void Deblock() => Av1Deblocker.Apply(Picture, _sequence, _frame, _grid);

    /// <summary>
    ///     The constrained directional enhancement filter, on the deblocked frame. When restoration will need that frame,
    ///     CDEF reads its copy rather than making one of its own.
    /// </summary>
    public void Cdef()
    {
        if (Restores)
            _deblocked = Picture.Clone();
        Av1Cdef.Apply(Picture, _deblocked, _sequence, _frame, _grid);
    }

    /// <summary>Upscales a frame coded at a reduced width to its full width, and the deblocked rows restoration reads.</summary>
    public void Superres()
    {
        if (_deblocked is not null)
            _deblocked = Replace(_deblocked, Av1Superres.Apply(_deblocked, _sequence, _frame));
        Picture = Replace(Picture, Av1Superres.Apply(Picture, _sequence, _frame));
    }

    /// <summary>Loop restoration, the last stage.</summary>
    public void Restore()
    {
        if (!Restores)
            return;
        Picture = Replace(Picture, Av1LoopRestoration.Apply(Picture, _deblocked ?? Picture, _sequence, _frame, _restorationUnits));
        _deblocked?.Release();
        _deblocked = null;
    }

    /// <summary>Gives every frame the decoder still holds back to the pool, <see cref="Picture" /> included.</summary>
    public void Release()
    {
        Picture.Release();
        _deblocked?.Release();
        _deblocked = null;
    }

    /// <summary>A stage's result, the frame it replaced given back when it is a new one.</summary>
    private static Av1Frame Replace(Av1Frame previous, Av1Frame next)
    {
        if (!ReferenceEquals(previous, next))
            previous.Release();
        return next;
    }

    private bool Restores => _frame.RestorationType[0] != 0 || _frame.RestorationType[1] != 0 || _frame.RestorationType[2] != 0;
}
