namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The samples of a tile-component or a component as the decoder writes them: integers, or floats in the same bits
///     for the 9/7 wavelet, in memory from <see cref="NativeBufferPool" />, where a <see cref="PixelBuffer" /> keeps its
///     pixels. A plane of 8-bit RGBA's size is exactly an image's pixels, so the first component can become them
///     (<see cref="Detach" />) instead of being copied into a second buffer.
/// </summary>
/// <remarks>
///     Disposing gives the memory back, once, however often it is called: a palette may map one component to two channels,
///     so the same plane can be disposed twice. A finalizer gives back what a caller forgot, as a pixel buffer's does.
/// </remarks>
internal sealed unsafe class Jpeg2000Plane : IDisposable
{
    private nint _samples;

    public Jpeg2000Plane(int length)
    {
        Length = length;
        _samples = (nint)NativeBufferPool.Rent(Bytes(length));
    }

    /// <summary>How many samples the plane holds.</summary>
    public int Length { get; }

    public Span<int> Span => new((void*)Live, Length);

    /// <summary>The samples as floats, in the same bits, for the 9/7 wavelet.</summary>
    public Span<float> Floats => new((void*)Live, Length);

    /// <summary>
    ///     Hands the memory to a caller that takes it over, a pixel buffer of <see cref="Length" /> 4-byte pixels; the plane is
    ///     not read after, and disposing it gives back nothing.
    /// </summary>
    public byte* Detach()
    {
        var samples = Interlocked.Exchange(ref _samples, 0);
        return samples == 0 ? throw new ObjectDisposedException(nameof(Jpeg2000Plane)) : (byte*)samples;
    }

    public void Dispose()
    {
        Release();
        GC.SuppressFinalize(this);
    }

    ~Jpeg2000Plane() => Release();

    private void Release()
    {
        var samples = Interlocked.Exchange(ref _samples, 0);
        if (samples != 0)
            NativeBufferPool.Return((byte*)samples, Bytes(Length));
    }

    private nint Live => _samples == 0 ? throw new ObjectDisposedException(nameof(Jpeg2000Plane)) : _samples;

    private static nuint Bytes(int length) => (nuint)length * sizeof(int);
}
