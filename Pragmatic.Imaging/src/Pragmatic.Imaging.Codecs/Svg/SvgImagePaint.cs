using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     An image placed once by a transform, from its pixel coordinates to the canvas's: each pixel takes the
///     image at the point its centre maps back to, mixed from the four nearest image pixels, premultiplied, the edge pixels
///     standing for what is past the edge. It is meant to fill the image's own rectangle: unlike <see cref="ImagePattern" />,
///     nothing repeats.
/// </summary>
internal sealed record SvgImagePaint : Paint
{
    private readonly byte[] _premultiplied;
    private readonly int _width;
    private readonly int _height;
    private readonly Matrix3x2 _inverse;

    /// <param name="image">An 8-bit RGBA image, straight alpha; copied.</param>
    /// <param name="transform">Where the image goes; it can be undone.</param>
    public SvgImagePaint(PixelBuffer image, Matrix3x2 transform)
    {
        _width = image.Width;
        _height = image.Height;
        Matrix3x2.Invert(transform, out _inverse);
        _premultiplied = image.Pixels.ToArray();
        for (var i = 0; i < _premultiplied.Length; i += 4)
        {
            var a = _premultiplied[i + 3];
            for (var c = 0; c < 3; c++)
                _premultiplied[i + c] = (byte)((_premultiplied[i + c] * a + 127) / 255);
        }
    }

    internal override void Shade(int y, int left, Span<float> rgba)
    {
        for (var i = 0; i < rgba.Length; i += 4)
        {
            var source = Vector2.Transform(new Vector2(left + i / 4 + 0.5f, y + 0.5f), _inverse) - new Vector2(0.5f);
            var x0 = MathF.Floor(source.X);
            var y0 = MathF.Floor(source.Y);
            var fx = source.X - x0;
            var fy = source.Y - y0;
            var column = Math.Clamp((int)x0, 0, _width - 1);
            var row = Math.Clamp((int)y0, 0, _height - 1);
            var nextColumn = Math.Clamp((int)x0 + 1, 0, _width - 1);
            var nextRow = Math.Clamp((int)y0 + 1, 0, _height - 1);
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

    // The renderer places an image only through a transform it has checked can be undone.
    internal override void Validate()
    {
    }

    private float Sample(int row, int column, int channel) => _premultiplied[(row * _width + column) * 4 + channel];
}
