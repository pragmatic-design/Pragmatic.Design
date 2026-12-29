namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     A decoded component: its samples in rows, each in the range its <see cref="Precision" /> and signedness allow,
///     on a grid subsampled by <see cref="Dx" /> x <see cref="Dy" /> from the image's.
/// </summary>
internal sealed class Jpeg2000Component(int width, int height, Jpeg2000ComponentInfo info, int[] samples)
{
    public int Width => width;
    public int Height => height;
    public int Precision => info.Precision;
    public bool IsSigned => info.IsSigned;
    public int Dx => info.Dx;
    public int Dy => info.Dy;

    public ReadOnlySpan<int> Row(int y) => samples.AsSpan(y * width, width);
}
