using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     One image placed once by <see cref="Transform" />, from its pixel coordinates to the canvas's: each pixel takes the image
///     at the point its centre maps back to, either mixed from the four nearest image pixels, premultiplied, or, when not
///     <see cref="Smooth" />, from the one pixel it falls in. Unlike <see cref="ImagePattern" />, which repeats, a point past an
///     edge takes the edge's pixel, so the border of an image drawn on its own rectangle is its own colour and not a mix with
///     the opposite side. A PDF page's images are drawn so.
/// </summary>
/// <remarks>The image is held as 8-bit RGBA, premultiplied once here when it is to be mixed.</remarks>
internal sealed record ImageSample : Paint
{
    private readonly byte[] _pixels;
    private readonly Matrix3x2 _inverse;

    /// <param name="image">8-bit RGBA, copied.</param>
    /// <param name="transform">From the image's pixel coordinates to the canvas's; one that cannot be undone draws nothing.</param>
    /// <param name="smooth">
    ///     Whether pixels are mixed between samples; false gives each canvas pixel the sample it falls in, so an image
    ///     magnified shows its samples as sharp blocks, which is what a PDF image without <c>/Interpolate</c> asks for.
    /// </param>
    public ImageSample(PixelBuffer image, Matrix3x2 transform, bool smooth = true)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Format != PixelFormat.Rgba8)
            throw new ArgumentException("An image sample is drawn from 8-bit RGBA.", nameof(image));
        Width = image.Width;
        Height = image.Height;
        Transform = transform;
        Smooth = smooth;
        Matrix3x2.Invert(transform, out _inverse);
        _pixels = new byte[Width * Height * 4];
        for (var y = 0; y < Height; y++)
        {
            var row = image.Row(y);
            if (!smooth)
            {
                row[..(Width * 4)].CopyTo(_pixels.AsSpan(y * Width * 4));
                continue;
            }

            for (var x = 0; x < Width * 4; x += 4)
            {
                var a = row[x + 3];
                var o = y * Width * 4 + x;
                for (var c = 0; c < 3; c++)
                    _pixels[o + c] = (byte)((row[x + c] * a + 127) / 255);
                _pixels[o + 3] = a;
            }
        }
    }

    public int Width { get; }

    public int Height { get; }

    public Matrix3x2 Transform { get; }

    public bool Smooth { get; }

    internal override void Shade(int y, int left, Span<float> rgba)
    {
        for (var i = 0; i < rgba.Length; i += 4)
        {
            var centre = Vector2.Transform(new Vector2(left + i / 4 + 0.5f, y + 0.5f), _inverse);
            if (!Smooth)
            {
                var o = ((int)Math.Clamp(MathF.Floor(centre.Y), 0, Height - 1) * Width + (int)Math.Clamp(MathF.Floor(centre.X), 0, Width - 1)) * 4;
                for (var c = 0; c < 4; c++)
                    rgba[i + c] = _pixels[o + c] / 255f;
                continue;
            }

            var source = centre - new Vector2(0.5f);
            var sx = Math.Clamp(source.X, 0f, Width - 1);
            var sy = Math.Clamp(source.Y, 0f, Height - 1);
            var x0 = (int)sx;
            var y0 = (int)sy;
            var fx = sx - x0;
            var fy = sy - y0;
            var x1 = Math.Min(x0 + 1, Width - 1);
            var y1 = Math.Min(y0 + 1, Height - 1);
            var alpha = 0f;
            for (var c = 3; c >= 0; c--)
            {
                var top = Sample(y0, x0, c) + fx * (Sample(y0, x1, c) - Sample(y0, x0, c));
                var bottom = Sample(y1, x0, c) + fx * (Sample(y1, x1, c) - Sample(y1, x0, c));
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
        var determinant = Transform.GetDeterminant();
        if (!float.IsFinite(determinant) || determinant == 0 || !float.IsFinite(Transform.M31) || !float.IsFinite(Transform.M32))
            throw new ArgumentOutOfRangeException(nameof(Transform), Transform, "An image's transform has finite values and can be undone.");
    }

    private float Sample(int row, int column, int channel) => _pixels[(row * Width + column) * 4 + channel];
}
