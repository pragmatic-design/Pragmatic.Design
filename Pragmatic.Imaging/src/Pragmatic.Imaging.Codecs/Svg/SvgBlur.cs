namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     <c>feGaussianBlur</c> on premultiplied RGBA floats, transparent beyond the edges, each axis with its own standard
///     deviation in pixels. As the specification allows, a deviation of 2 or more is three box blurs, of the width it gives
///     (offset half a pixel each way when even); a smaller one is the Gaussian itself, three deviations each side. A
///     deviation of zero leaves that axis as it is.
/// </summary>
internal static class SvgBlur
{
    public static void Blur(float[] pixels, int width, int height, float deviationX, float deviationY)
    {
        var scratch = new float[pixels.Length];
        if (deviationX > 0)
            Axis(pixels, scratch, width, height, deviationX, horizontal: true);
        if (deviationY > 0)
            Axis(pixels, scratch, width, height, deviationY, horizontal: false);
    }

    private static void Axis(float[] pixels, float[] scratch, int width, int height, float deviation, bool horizontal)
    {
        if (deviation >= 2)
        {
            var d = (int)MathF.Floor(deviation * 3 * MathF.Sqrt(2 * MathF.PI) / 4 + 0.5f);
            if (d % 2 == 1)
            {
                var half = (d - 1) / 2;
                Box(pixels, scratch, width, height, half, half, horizontal);
                Box(scratch, pixels, width, height, half, half, horizontal);
                Box(pixels, scratch, width, height, half, half, horizontal);
            }
            else
            {
                var half = d / 2;
                Box(pixels, scratch, width, height, half, half - 1, horizontal);
                Box(scratch, pixels, width, height, half - 1, half, horizontal);
                Box(pixels, scratch, width, height, half, half, horizontal);
            }

            Array.Copy(scratch, pixels, pixels.Length);
            return;
        }

        Gaussian(pixels, scratch, width, height, deviation, horizontal);
        Array.Copy(scratch, pixels, pixels.Length);
    }

    // Each output pixel the mean of the box from left pixels before it to right pixels after, what is past an edge zero.
    private static void Box(float[] from, float[] to, int width, int height, int left, int right, bool horizontal)
    {
        var lines = horizontal ? height : width;
        var length = horizontal ? width : height;
        var step = horizontal ? 4 : width * 4;
        var size = left + right + 1;
        for (var line = 0; line < lines; line++)
        {
            var start = horizontal ? line * width * 4 : line * 4;
            for (var c = 0; c < 4; c++)
            {
                var sum = 0f;
                for (var i = 0; i < Math.Min(right, length); i++)
                    sum += from[start + i * step + c];
                for (var i = 0; i < length; i++)
                {
                    var enter = i + right;
                    if (enter < length)
                        sum += from[start + enter * step + c];
                    var leave = i - left - 1;
                    if (leave >= 0)
                        sum -= from[start + leave * step + c];
                    to[start + i * step + c] = sum / size;
                }
            }
        }
    }

    private static void Gaussian(float[] from, float[] to, int width, int height, float deviation, bool horizontal)
    {
        var radius = (int)MathF.Ceiling(deviation * 3);
        var kernel = new float[radius * 2 + 1];
        var total = 0f;
        for (var i = -radius; i <= radius; i++)
            total += kernel[i + radius] = MathF.Exp(-(i * i) / (2 * deviation * deviation));
        for (var i = 0; i < kernel.Length; i++)
            kernel[i] /= total;

        var lines = horizontal ? height : width;
        var length = horizontal ? width : height;
        var step = horizontal ? 4 : width * 4;
        for (var line = 0; line < lines; line++)
        {
            var start = horizontal ? line * width * 4 : line * 4;
            for (var i = 0; i < length; i++)
            {
                float r = 0, g = 0, b = 0, a = 0;
                for (var k = -radius; k <= radius; k++)
                {
                    var j = i + k;
                    if (j < 0 || j >= length)
                        continue;
                    var at = start + j * step;
                    var w = kernel[k + radius];
                    r += from[at] * w;
                    g += from[at + 1] * w;
                    b += from[at + 2] * w;
                    a += from[at + 3] * w;
                }

                var o = start + i * step;
                to[o] = r;
                to[o + 1] = g;
                to[o + 2] = b;
                to[o + 3] = a;
            }
        }
    }
}
