namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     <see cref="Resampler.Resize(PixelBuffer, int, int, ResizeFilter, bool)" /> of opaque 8-bit RGBA whose rows arrive one at a time, top
///     to bottom: the same halvings, decided from the sizes alone as the resampler decides them, then the same kernel, each stage holding
///     a few rows or the kernel's window and never the image. The bytes are the resampler's. Every pixel must be opaque, which a JPEG decode's are: the resampler checks for
///     translucency on the whole image first, which rows that have not arrived yet cannot answer.
/// </summary>
internal sealed class StreamingResize : IRowSink, IDisposable
{
    private readonly IRowSink _head;
    private readonly List<IDisposable> _stages = [];
    private readonly PixelBuffer? _destination;

    /// <summary>The resize into <see cref="Destination" />, which the caller owns.</summary>
    public StreamingResize(int sourceWidth, int sourceHeight, int width, int height, ResizeFilter filter)
        : this(sourceWidth, sourceHeight, width, height, filter, output: null)
    {
    }

    /// <summary>
    ///     The resize with its rows handed to <paramref name="output" /> as each is final, top to bottom: the bytes
    ///     <see cref="Destination" /> would hold, without the image (#988). With an output there is no <see cref="Destination" />; with
    ///     null, the rows go into it. <paramref name="geometry" /> places rows that are a reduction of the source on it, a JPEG decoded at
    ///     a DCT reduction (#1086); null for rows that are the source.
    /// </summary>
    public StreamingResize(int sourceWidth, int sourceHeight, int width, int height, ResizeFilter filter, IRowSink? output,
        (AxisGeometry Horizontal, AxisGeometry Vertical)? geometry = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (filter == ResizeFilter.Nearest)
            throw new ArgumentOutOfRangeException(nameof(filter), filter, "Nearest neighbour does not stream; resize the whole image.");

        // The sizes each halving reads, as Resampler.Resize halves: once at least, while still twice the target on both sides.
        List<(int Width, int Height)> halvings = [];
        var (reducedWidth, reducedHeight) = (sourceWidth, sourceHeight);
        var (horizontal, vertical) = geometry ?? (AxisGeometry.Of(sourceWidth), AxisGeometry.Of(sourceHeight));
        if (sourceWidth >= width * 2 && sourceHeight >= height * 2)
        {
            do
            {
                halvings.Add((reducedWidth, reducedHeight));
                (horizontal, vertical) = (horizontal.Halved(reducedWidth), vertical.Halved(reducedHeight));
                (reducedWidth, reducedHeight) = HalvingRowSink.Halved(reducedWidth, reducedHeight);
            }
            while (reducedWidth >= width * 2 && reducedHeight >= height * 2);
        }

        _destination = output is null ? new PixelBuffer(width, height) : null;
        try
        {
            IRowSink next;
            if (halvings.Count > 0 && reducedWidth == width && reducedHeight == height)
            {
                next = output ?? new BufferRowSink(_destination!);
            }
            else
            {
                // Boxed once, so the sink the rows reach and the stage disposed are the same instance.
                IRowSink kernel = output is null
                    ? new KernelRowSink(reducedWidth, reducedHeight, (horizontal, vertical), PixelFormat.Rgba8, translucent: false, filter, _destination!)
                    : new KernelRowSink(reducedWidth, reducedHeight, (horizontal, vertical), PixelFormat.Rgba8, translucent: false, filter, width, height,
                        output);
                _stages.Add((IDisposable)kernel);
                next = kernel;
            }

            for (var i = halvings.Count - 1; i >= 0; i--)
            {
                var halving = new HalvingRowSink(halvings[i].Width, halvings[i].Height, next);
                _stages.Add(halving);
                next = halving;
            }

            _head = next;
        }
        catch
        {
            Dispose();
            _destination?.Dispose();
            throw;
        }
    }

    /// <summary>The resized image, complete once the source's last row has been accepted. The caller owns it.</summary>
    /// <exception cref="InvalidOperationException">The rows go to a sink, and there is no image.</exception>
    public PixelBuffer Destination => _destination ?? throw new InvalidOperationException("This resize hands its rows to a sink; it has no destination image.");

    public void Accept(Span<byte> row) => _head.Accept(row);

    public void Dispose()
    {
        foreach (var stage in _stages)
            stage.Dispose();
        _stages.Clear();
    }
}
