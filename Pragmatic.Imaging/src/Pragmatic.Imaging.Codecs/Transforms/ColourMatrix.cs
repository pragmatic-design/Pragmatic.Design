using System.Runtime.Intrinsics;

namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     The colour adjustments that are a linear map of red, green and blue: saturation, hue rotation, sepia, inversion and
///     tint. Each is the matrix the CSS Filter Effects specification defines for it (W3C, Filter Effects Module Level 1,
///     §13.1), applied to straight, not premultiplied, colour; alpha is kept.
/// </summary>
/// <remarks>
///     <para>
///         A pixel is a four-lane vector and the map four multiply-adds of a broadcast channel by a column, so one pass does
///         every channel, in any format: 8-bit RGBA directly, every other format widened to floats a row at a time. The
///         result is rounded half up and clamped, as narrowing rounds everywhere else.
///     </para>
///     <para>
///         The matrices are the specification's as written, with its luma weights rounded to 0.213, 0.715 and 0.072; the
///         tint, which it does not define, takes the exact ones (0.2126, 0.7152, 0.0722). They act on sRGB values as stored:
///         the specification's own space for them is linear RGB, which browsers do not use for these filters either.
///     </para>
///     <para>A grey format stays grey: the result narrows to its red channel, as every operation's does.</para>
/// </remarks>
public static class ColourMatrix
{
    /// <summary>
    ///     Scales saturation: 0 is greyscale, 1 the image as it is, above 1 more vivid (CSS <c>saturate()</c>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is negative, NaN or infinite.</exception>
    public static void Saturate(PixelBuffer image, float amount)
    {
        ArgumentNullException.ThrowIfNull(image);
        RequireFinite(amount, 0f, float.MaxValue, nameof(amount));
        var s = amount;
        Apply(image, [
            0.213f + 0.787f * s, 0.715f - 0.715f * s, 0.072f - 0.072f * s,
            0.213f - 0.213f * s, 0.715f + 0.285f * s, 0.072f - 0.072f * s,
            0.213f - 0.213f * s, 0.715f - 0.715f * s, 0.072f + 0.928f * s,
        ], 0f);
    }

    /// <summary>Rotates every hue by <paramref name="degrees" />, keeping luma (CSS <c>hue-rotate()</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The angle is NaN or infinite.</exception>
    public static void HueRotate(PixelBuffer image, float degrees)
    {
        ArgumentNullException.ThrowIfNull(image);
        RequireFinite(degrees, float.MinValue, float.MaxValue, nameof(degrees));
        var radians = degrees * MathF.PI / 180f;
        var (sin, cos) = MathF.SinCos(radians);
        Apply(image, [
            0.213f + cos * 0.787f - sin * 0.213f, 0.715f - cos * 0.715f - sin * 0.715f, 0.072f - cos * 0.072f + sin * 0.928f,
            0.213f - cos * 0.213f + sin * 0.143f, 0.715f + cos * 0.285f + sin * 0.140f, 0.072f - cos * 0.072f - sin * 0.283f,
            0.213f - cos * 0.213f - sin * 0.787f, 0.715f - cos * 0.715f + sin * 0.715f, 0.072f + cos * 0.928f + sin * 0.072f,
        ], 0f);
    }

    /// <summary>Tones toward sepia: 0 is the image as it is, 1 full sepia (CSS <c>sepia()</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is outside 0..1.</exception>
    public static void Sepia(PixelBuffer image, float amount)
    {
        ArgumentNullException.ThrowIfNull(image);
        RequireFinite(amount, 0f, 1f, nameof(amount));
        var k = 1f - amount;
        Apply(image, [
            0.393f + 0.607f * k, 0.769f - 0.769f * k, 0.189f - 0.189f * k,
            0.349f - 0.349f * k, 0.686f + 0.314f * k, 0.168f - 0.168f * k,
            0.272f - 0.272f * k, 0.534f - 0.534f * k, 0.131f + 0.869f * k,
        ], 0f);
    }

    /// <summary>Each colour channel becomes its complement; alpha is kept (CSS <c>invert(1)</c>).</summary>
    public static void Invert(PixelBuffer image)
    {
        ArgumentNullException.ThrowIfNull(image);
        Apply(image, [-1f, 0f, 0f, 0f, -1f, 0f, 0f, 0f, -1f], 1f);
    }

    /// <summary>
    ///     Tints toward a colour: each pixel's luma times the colour, mixed with the pixel by <paramref name="amount" />. 1
    ///     makes a duotone from black to the colour; 0 leaves the image as it is.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is outside 0..1.</exception>
    public static void Tint(PixelBuffer image, byte red, byte green, byte blue, float amount)
    {
        ArgumentNullException.ThrowIfNull(image);
        RequireFinite(amount, 0f, 1f, nameof(amount));
        var k = 1f - amount;
        ReadOnlySpan<float> tint = [red / 255f * amount, green / 255f * amount, blue / 255f * amount];
        ReadOnlySpan<float> luma = [0.2126f, 0.7152f, 0.0722f];
        Span<float> matrix = stackalloc float[9];
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
                matrix[row * 3 + column] = tint[row] * luma[column] + (row == column ? k : 0f);
        }

        Apply(image, matrix, 0f);
    }

    // out = M · rgb + offset · scale, for the three colour channels; alpha is kept. The matrix is row-major, 3×3.
    private static void Apply(PixelBuffer image, ReadOnlySpan<float> matrix, float offset)
    {
        if (image.Format == PixelFormat.Rgba8)
        {
            Apply8(image.Pixels, matrix, offset * 255f);
            return;
        }

        var scale = PixelRows.Scale(image.Format);
        var floats = System.Buffers.ArrayPool<float>.Shared.Rent(image.Width * 4);
        try
        {
            var row = floats.AsSpan(0, image.Width * 4);
            var columns = Columns(matrix, offset * scale);
            for (var y = 0; y < image.Height; y++)
            {
                PixelRows.Widen(image.Format, image.Row(y), row);
                for (var x = 0; x < row.Length; x += 4)
                {
                    var pixel = Map(Vector128.Create(row[x], row[x + 1], row[x + 2], row[x + 3]), columns);
                    row[x] = pixel[0];
                    row[x + 1] = pixel[1];
                    row[x + 2] = pixel[2];
                }

                PixelRows.Narrow(image.Format, row, image.Row(y));
            }
        }
        finally
        {
            System.Buffers.ArrayPool<float>.Shared.Return(floats);
        }
    }

    private static void Apply8(Span<byte> pixels, ReadOnlySpan<float> matrix, float offset)
    {
        var columns = Columns(matrix, offset);
        var half = Vector128.Create(0.5f);
        var top = Vector128.Create(255f);
        var i = Vector256.IsHardwareAccelerated ? Apply8Vector(pixels, matrix, offset) : 0;
        for (; i < pixels.Length; i += 4)
        {
            var pixel = Map(Vector128.Create(pixels[i], pixels[i + 1], pixels[i + 2], 0f), columns);
            var rounded = Vector128.Min(Vector128.Max(pixel + half, Vector128<float>.Zero), top);
            pixels[i] = (byte)rounded[0];
            pixels[i + 1] = (byte)rounded[1];
            pixels[i + 2] = (byte)rounded[2];
        }
    }

    // Eight pixels a step, as greyscale does: the channels widened to floats, mapped, rounded half up and clamped, and
    // written back under the original alpha. Returns where the scalar path takes over.
    private static int Apply8Vector(Span<byte> pixels, ReadOnlySpan<float> m, float offset)
    {
        var byteMask = Vector256.Create(0xFFu);
        var alphaMask = Vector256.Create(0xFF000000u);
        var start = Vector256.Create(offset + 0.5f);
        var top = Vector256.Create(255f);
        var i = 0;
        for (; i + 32 <= pixels.Length; i += 32)
        {
            var span = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(pixels.Slice(i, 32));
            var words = Vector256.Create<uint>(span);
            var r = Vector256.ConvertToSingle((words & byteMask).AsInt32());
            var g = Vector256.ConvertToSingle(((words >> 8) & byteMask).AsInt32());
            var b = Vector256.ConvertToSingle(((words >> 16) & byteMask).AsInt32());
            var red = Channel(m[0] * r + m[1] * g + m[2] * b + start, top);
            var green = Channel(m[3] * r + m[4] * g + m[5] * b + start, top);
            var blue = Channel(m[6] * r + m[7] * g + m[8] * b + start, top);
            ((words & alphaMask) | red | (green << 8) | (blue << 16)).CopyTo(span);
        }

        return i;

        static Vector256<uint> Channel(Vector256<float> value, Vector256<float> top) =>
            Vector256.ConvertToInt32(Vector256.Min(Vector256.Max(value, Vector256<float>.Zero), top)).AsUInt32();
    }

    // The matrix's columns as vectors, the alpha lane zero, and the offset as a fourth.
    private static (Vector128<float> Red, Vector128<float> Green, Vector128<float> Blue, Vector128<float> Offset) Columns(
        ReadOnlySpan<float> m, float offset) =>
        (Vector128.Create(m[0], m[3], m[6], 0f), Vector128.Create(m[1], m[4], m[7], 0f), Vector128.Create(m[2], m[5], m[8], 0f),
         Vector128.Create(offset, offset, offset, 0f));

    private static Vector128<float> Map(
        Vector128<float> pixel, (Vector128<float> Red, Vector128<float> Green, Vector128<float> Blue, Vector128<float> Offset) m) =>
        m.Red * Vector128.Create(pixel[0]) + m.Green * Vector128.Create(pixel[1]) + m.Blue * Vector128.Create(pixel[2]) + m.Offset;

    private static void RequireFinite(float value, float minimum, float maximum, string name)
    {
        if (!float.IsFinite(value) || value < minimum || value > maximum)
            throw new ArgumentOutOfRangeException(name, value, $"Must be a finite number from {minimum} to {maximum}.");
    }
}
