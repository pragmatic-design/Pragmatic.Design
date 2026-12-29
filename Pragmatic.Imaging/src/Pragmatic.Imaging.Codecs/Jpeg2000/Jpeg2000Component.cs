namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     A decoded component: its samples in rows, each in the range its <see cref="Precision" /> and signedness allow,
///     on a grid subsampled by <see cref="Dx" /> x <see cref="Dy" /> from the image's, its first sample at
///     (<see cref="X0" />, <see cref="Y0" />) of that grid.
/// </summary>
/// <remarks>
///     The samples are in an array when a conversion after the decoder made them, in the decoder's <see cref="Plane" />
///     otherwise; <see cref="Return" /> gives a plane back to the pool.
/// </remarks>
internal sealed class Jpeg2000Component
{
    private readonly int[]? _samples;

    public Jpeg2000Component(int width, int height, Jpeg2000ComponentInfo info, int[] samples, long x0 = 0, long y0 = 0)
        : this(width, height, info, x0, y0) => _samples = samples;

    public Jpeg2000Component(int width, int height, Jpeg2000ComponentInfo info, Jpeg2000Plane plane, long x0 = 0, long y0 = 0)
        : this(width, height, info, x0, y0) => Plane = plane;

    private Jpeg2000Component(int width, int height, Jpeg2000ComponentInfo info, long x0, long y0)
    {
        Width = width;
        Height = height;
        Info = info;
        X0 = x0;
        Y0 = y0;
    }

    public int Width { get; }
    public int Height { get; }
    public Jpeg2000ComponentInfo Info { get; }
    public int Precision => Info.Precision;
    public bool IsSigned => Info.IsSigned;
    public int Dx => Info.Dx;
    public int Dy => Info.Dy;
    public long X0 { get; }
    public long Y0 { get; }

    /// <summary>Where the decoder wrote the samples, or null when they are in an array.</summary>
    public Jpeg2000Plane? Plane { get; }

    /// <summary>Every sample, row after row.</summary>
    public ReadOnlySpan<int> Samples => _samples ?? Plane!.Span[..(Width * Height)];

    public ReadOnlySpan<int> Row(int y) => Samples.Slice(y * Width, Width);

    /// <summary>Gives the plane back to the pool; the component is not read after. Samples in an array are left to the collector.</summary>
    public void Return() => Plane?.Dispose();
}
