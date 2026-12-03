using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     An image repeated in both directions, placed by <see cref="Transform" /> (identity: its top-left corner at the
///     origin, one image pixel to one pixel). Each pixel takes the image at the point its centre maps back to, mixed from the
///     four nearest image pixels, premultiplied, as Skia's linear sampling does.
/// </summary>
/// <remarks>
///     The pattern keeps an 8-bit RGBA copy of the image as it was when the pattern was made, premultiplied: later changes
///     to the image do not reach it, and a deeper image is drawn at 8 bits.
/// </remarks>
public sealed record ImagePattern : Paint
{
    private readonly byte[] _premultiplied;

    /// <param name="image">The image to repeat; copied.</param>
    /// <param name="transform">Where the image goes: from its pixel coordinates to the canvas's.</param>
    public ImagePattern(PixelBuffer image, Matrix3x2 transform)
    {
        ArgumentNullException.ThrowIfNull(image);
        Width = image.Width;
        Height = image.Height;
        Transform = transform;
        var rgba = PixelConversion.ToRgba8(image);
        try
        {
            _premultiplied = rgba.Pixels.ToArray();
        }
        finally
        {
            if (!ReferenceEquals(rgba, image))
                rgba.Dispose();
        }

        for (var i = 0; i < _premultiplied.Length; i += 4)
        {
            var a = _premultiplied[i + 3];
            for (var c = 0; c < 3; c++)
                _premultiplied[i + c] = (byte)((_premultiplied[i + c] * a + 127) / 255);
        }
    }

    public int Width { get; }

    public int Height { get; }

    public Matrix3x2 Transform { get; init; }

    internal override void Shade(int y, int left, Span<float> rgba)
    {
        Matrix3x2.Invert(Transform, out var inverse);
        for (var i = 0; i < rgba.Length; i += 4)
        {
            var source = Vector2.Transform(new Vector2(left + i / 4 + 0.5f, y + 0.5f), inverse) - new Vector2(0.5f);
            var x0 = MathF.Floor(source.X);
            var y0 = MathF.Floor(source.Y);
            var fx = source.X - x0;
            var fy = source.Y - y0;
            var column = Wrap((int)x0, Width);
            var row = Wrap((int)y0, Height);
            var nextColumn = column + 1 == Width ? 0 : column + 1;
            var nextRow = row + 1 == Height ? 0 : row + 1;
            var alpha = 0f;
            for (var c = 3; c >= 0; c--)
            {
                var top = Sample(row, column, c) + fx * (Sample(row, nextColumn, c) - Sample(row, column, c));
                var bottom = Sample(nextRow, column, c) + fx * (Sample(nextRow, nextColumn, c) - Sample(nextRow, column, c));
                var value = (top + fy * (bottom - top)) / 255f;
                if (c == 3)
                {
                    alpha = value;
                    rgba[i + 3] = value;
                }
                else
                {
                    rgba[i + c] = alpha > 0 ? Math.Min(value / alpha, 1f) : 0f;
                }
            }
        }
    }

    internal override void Validate()
    {
        if (!float.IsFinite(Transform.GetDeterminant()) || Transform.GetDeterminant() == 0 || !float.IsFinite(Transform.M31) || !float.IsFinite(Transform.M32))
            throw new ArgumentOutOfRangeException(nameof(Transform), Transform, "A pattern's transform has finite values and can be undone.");
    }

    private float Sample(int row, int column, int channel) => _premultiplied[(row * Width + column) * 4 + channel];

    private static int Wrap(int value, int size)
    {
        var wrapped = value % size;
        return wrapped < 0 ? wrapped + size : wrapped;
    }
}
