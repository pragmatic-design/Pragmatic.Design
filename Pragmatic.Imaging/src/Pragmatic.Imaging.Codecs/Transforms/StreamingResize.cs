namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     <see cref="Resampler.Resize" /> of opaque 8-bit RGBA whose rows arrive one at a time, top to bottom: the same 2×2 halvings, decided
///     from the sizes alone as the resampler decides them, then the same kernel, each stage holding a pair of rows or the kernel's window
///     and never the image. The bytes are the resampler's. Every pixel must be opaque, which a JPEG decode's are: the resampler checks for
///     translucency on the whole image first, which rows that have not arrived yet cannot answer.
/// </summary>
internal sealed class StreamingResize : IRowSink, IDisposable
{
    private readonly IRowSink _head;
    private readonly List<IDisposable> _stages = [];

    public StreamingResize(int sourceWidth, int sourceHeight, int width, int height, ResizeFilter filter)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (filter == ResizeFilter.Nearest)
            throw new ArgumentOutOfRangeException(nameof(filter), filter, "Nearest neighbour does not stream; resize the whole image.");

        // The sizes each halving reads, as Resampler.Resize halves: once at least, while still twice the target on both sides.
        List<(int Width, int Height)> halvings = [];
        var (reducedWidth, reducedHeight) = (sourceWidth, sourceHeight);
        if (sourceWidth >= width * 2 && sourceHeight >= height * 2)
        {
            do
            {
                halvings.Add((reducedWidth, reducedHeight));
                (reducedWidth, reducedHeight) = HalvingRowSink.Halved(reducedWidth, reducedHeight);
            }
            while (reducedWidth >= width * 2 && reducedHeight >= height * 2);
        }

        Destination = new PixelBuffer(width, height);
        try
        {
            IRowSink next;
            if (halvings.Count > 0 && reducedWidth == width && reducedHeight == height)
            {
                next = new BufferRowSink(Destination);
            }
            else
            {
                // Boxed once, so the sink the rows reach and the stage disposed are the same instance.
                IRowSink kernel = new KernelRowSink(reducedWidth, reducedHeight, PixelFormat.Rgba8, translucent: false, filter, Destination);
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
            Destination.Dispose();
            throw;
        }
    }

    /// <summary>The resized image, complete once the source's last row has been accepted. The caller owns it.</summary>
    public PixelBuffer Destination { get; }

    public void Accept(Span<byte> row) => _head.Accept(row);

    public void Dispose()
    {
        foreach (var stage in _stages)
            stage.Dispose();
        _stages.Clear();
    }
}
