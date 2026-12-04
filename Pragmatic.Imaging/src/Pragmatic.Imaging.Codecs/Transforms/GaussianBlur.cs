using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     A separable Gaussian blur and the unsharp mask built on it, with the kernel the <c>image</c> crate
///     builds for the same sigma (its size and its weights), edges clamped, horizontal pass first, every
///     channel alpha included, rounded to nearest at the end. Summation order differs from the crate's,
///     so a channel can land one unit away from the native library's on a rounding boundary. A row with
///     any translucent pixel is filtered premultiplied, so the colour of a pixel nobody sees does not leak
///     into its visible neighbours; an opaque row, where premultiplying changes nothing, stays straight.
///     So an opaque image takes exactly the native library's arithmetic, and pays nothing for the check:
///     each row is asked while it is being read.
/// </summary>
/// <remarks>
///     The crate converts the whole image to floats twice over (16 bytes a pixel each). Here the
///     horizontally filtered rows sit in a ring of kernel-height rows, filled as the vertical pass walks
///     down, so the extra memory is the ring, not the image.
/// </remarks>
public static class GaussianBlur
{
    // The most taps a kernel takes on the stack, a kilobyte; a larger one, sigma past about 38, comes from the pool.
    private const int StackTaps = 256;

    /// <summary>
    ///     Blurs with standard deviation <paramref name="sigma" /> pixels. Zero means the crate's default
    ///     of 0.8, as the native library's <c>blur</c> treats it.
    /// </summary>
    public static PixelBuffer Blur(PixelBuffer source, float sigma)
    {
        ArgumentNullException.ThrowIfNull(source);
        sigma = sigma == 0f ? 0.8f : sigma;
        var size = KernelSize(sigma);
        var rented = size > StackTaps ? ArrayPool<float>.Shared.Rent(size) : null;
        var kernel = rented is null ? stackalloc float[size] : rented.AsSpan(0, size);
        try
        {
            Kernel(sigma, kernel);
            return Convolve(source, kernel);
        }
        finally
        {
            if (rented is not null)
                ArrayPool<float>.Shared.Return(rented);
        }
    }

    /// <summary>
    ///     Sharpens by adding back <paramref name="amount" /> times the difference from a blur of
    ///     <paramref name="sigma" />, on each channel whose difference exceeds <paramref name="threshold" />,
    ///     clamped to 0..255. The blur is rounded to the format before the difference is taken, as the crate
    ///     takes it; an amount of one is the crate's own rule.
    /// </summary>
    public static PixelBuffer Unsharpen(PixelBuffer source, float sigma, int threshold, float amount = 1f)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!float.IsFinite(amount) || amount < 0f)
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "The amount must be a finite number, zero or more.");
        var size = KernelSize(sigma);
        var rentedKernel = size > StackTaps ? ArrayPool<float>.Shared.Rent(size) : null;
        var kernel = rentedKernel is null ? stackalloc float[size] : rentedKernel.AsSpan(0, size);
        PixelBuffer result;
        try
        {
            Kernel(sigma, kernel);
            result = Convolve(source, kernel);
        }
        finally
        {
            if (rentedKernel is not null)
                ArrayPool<float>.Shared.Return(rentedKernel);
        }

        var format = source.Format;
        var scale = PixelRows.Scale(format);
        var limit = threshold * scale / 255f;
        var floats = source.Width * 4;
        var pool = ArrayPool<float>.Shared;
        var original = pool.Rent(floats);
        var blurred = pool.Rent(floats);
        try
        {
            for (var y = 0; y < source.Height; y++)
            {
                var from = source.Row(y);
                var to = result.Row(y);
                // Both rows are read by the rule anyway: asking them first costs a pass over memory in cache.
                if (format.HasAlpha() && !(PixelRows.IsOpaqueRow(format, from) && PixelRows.IsOpaqueRow(format, to)))
                    SharpenPremultipliedRow(format, from, to, original.AsSpan(0, floats), blurred.AsSpan(0, floats), scale, limit, amount);
                else if (format == PixelFormat.Rgba8)
                    SharpenRgba8Row(from, to, threshold, amount);
                else
                    SharpenRow(format, from, to, original.AsSpan(0, floats), blurred.AsSpan(0, floats), scale, limit, amount);
            }
        }
        catch
        {
            result.Dispose();
            throw;
        }
        finally
        {
            pool.Return(original);
            pool.Return(blurred);
        }

        return result;
    }

    // The crate's rule on 8-bit RGBA, the difference in integers; at an amount of one the sum is an integer and the
    // rounding leaves it as the crate's.
    private static void SharpenRgba8Row(ReadOnlySpan<byte> original, Span<byte> blurred, int threshold, float amount)
    {
        for (var i = 0; i < original.Length; i++)
        {
            var diff = original[i] - blurred[i];
            blurred[i] = Math.Abs(diff) > threshold ? PixelRows.To8(original[i] + amount * diff) : original[i];
        }
    }

    // The same rule on any other format, the threshold in 8-bit steps scaled to the format's.
    private static void SharpenRow(PixelFormat format, ReadOnlySpan<byte> from, Span<byte> to, Span<float> original, Span<float> blurred, float scale, float limit, float amount)
    {
        PixelRows.Widen(format, from, original);
        PixelRows.Widen(format, to, blurred);
        for (var i = 0; i < original.Length; i++)
        {
            var diff = original[i] - blurred[i];
            blurred[i] = MathF.Abs(diff) > limit ? Math.Clamp(original[i] + amount * diff, 0f, scale) : original[i];
        }

        PixelRows.Narrow(format, blurred, to);
    }

    // The rule on premultiplied pixels. Colour and alpha are sharpened alike, so their ratio, the colour that shows,
    // holds; the colour is divided back by the alpha before the alpha is clamped, or an alpha pushed past opaque would
    // brighten it.
    private static void SharpenPremultipliedRow(PixelFormat format, ReadOnlySpan<byte> from, Span<byte> to, Span<float> original, Span<float> blurred, float scale, float limit, float amount)
    {
        PixelRows.Widen(format, from, original);
        PixelRows.Widen(format, to, blurred);
        PixelRows.Premultiply(original, scale);
        PixelRows.Premultiply(blurred, scale);
        for (var i = 0; i < original.Length; i++)
        {
            var diff = original[i] - blurred[i];
            blurred[i] = MathF.Abs(diff) > limit ? original[i] + amount * diff : original[i];
        }

        PixelRows.Unpremultiply(blurred, scale);
        PixelRows.Narrow(format, blurred, to);
    }

    /// <summary>The crate's kernel: odd size from sigma (at least 3), Gaussian weights normalised to one.</summary>
    internal static float[] Kernel(float sigma)
    {
        var kernel = new float[KernelSize(sigma)];
        Kernel(sigma, kernel);
        return kernel;
    }

    /// <summary>The crate's kernel size for <paramref name="sigma" />: odd, at least 3.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Sigma is not a positive, finite number.</exception>
    private static int KernelSize(float sigma)
    {
        if (!float.IsNormal(sigma) || sigma < 0f)
            throw new ArgumentOutOfRangeException(nameof(sigma), sigma, "Sigma must be a positive, finite number.");

        var size = (int)MathF.Max(((sigma - 0.8f) / 0.3f + 1f) * 2f + 1f, 3f);
        return size % 2 == 0 ? size + 1 : size;
    }

    // The crate's Gaussian weights, normalised to one, into a kernel of the size KernelSize gives.
    private static void Kernel(float sigma, Span<float> kernel)
    {
        var size = kernel.Length;
        var scale = 1f / (MathF.Sqrt(2f * MathF.PI) * sigma);
        var mean = (float)(size / 2);
        var sum = 0f;
        for (var x = 0; x < size; x++)
        {
            var t = (x - mean) / sigma;
            kernel[x] = MathF.Exp(-0.5f * MathF.Pow(t, 2f)) * scale;
            sum += kernel[x];
        }

        if (sum != 0f)
        {
            var normalise = 1f / sum;
            for (var x = 0; x < size; x++)
                kernel[x] *= normalise;
        }
    }

    private static PixelBuffer Convolve(PixelBuffer source, ReadOnlySpan<float> kernel)
    {
        var format = source.Format;
        var hasAlpha = format.HasAlpha();
        var scale = PixelRows.Scale(format);
        var (width, height) = (source.Width, source.Height);
        var size = kernel.Length;
        var half = size / 2;
        var rowFloats = width * 4;
        var pool = ArrayPool<float>.Shared;
        var padded = pool.Rent((width + 2 * half) * 4);
        var ring = pool.Rent(size * rowFloats);
        var sum = pool.Rent(rowFloats);
        // Which rows of the ring were premultiplied, slot for slot.
        var translucent = ArrayPool<bool>.Shared.Rent(size);
        var result = new PixelBuffer(width, height, format);
        try
        {
            var loaded = -1;
            for (var y = 0; y < height; y++)
            {
                for (; loaded < Math.Min(height - 1, y + half); loaded++)
                {
                    var slot = (loaded + 1) % size;
                    translucent[slot] = FilterRow(format, source.Row(loaded + 1), width, padded, kernel, ring.AsSpan(slot * rowFloats, rowFloats), hasAlpha, scale);
                }

                var acc = sum.AsSpan(0, rowFloats);
                acc.Clear();
                var mixed = false;
                for (var k = 0; k < size; k++)
                {
                    var sy = Math.Clamp(y + k - half, 0, height - 1);
                    PixelRows.MultiplyAdd(ring.AsSpan(sy % size * rowFloats, rowFloats), kernel[k], acc);
                    mixed |= translucent[sy % size];
                }

                // A premultiplied row among the ones summed makes the sum premultiplied: an opaque row is the same in
                // either form, so the sum divides back as a whole.
                if (mixed)
                    PixelRows.Unpremultiply(acc, scale);

                if (format == PixelFormat.Rgba8)
                {
                    // The crate's rounding, half away from zero: adding a half and truncating rounds up a sum just
                    // below a half whose low bits the addition drops.
                    var output = result.Row(y);
                    for (var i = 0; i < rowFloats; i++)
                        output[i] = (byte)Math.Clamp(MathF.Round(acc[i], MidpointRounding.AwayFromZero), 0f, 255f);
                }
                else
                {
                    PixelRows.Narrow(format, acc, result.Row(y));
                }
            }

            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
        finally
        {
            pool.Return(padded);
            pool.Return(ring);
            pool.Return(sum);
            ArrayPool<bool>.Shared.Return(translucent);
        }
    }

    /// <summary>
    ///     One source row, widened to floats in place inside its padding, its edge pixels repeated, convolved
    ///     horizontally. A row with a translucent pixel is premultiplied first; the return says whether it was.
    /// </summary>
    private static bool FilterRow(PixelFormat format, ReadOnlySpan<byte> row, int width, float[] padded, ReadOnlySpan<float> kernel, Span<float> output, bool hasAlpha, float scale)
    {
        var half = kernel.Length / 2;
        var line = padded.AsSpan(0, (width + 2 * half) * 4);
        var pixels = line.Slice(half * 4, width * 4);
        PixelRows.Widen(format, row, pixels);
        var translucent = hasAlpha && !PixelRows.IsOpaqueRow(format, row);
        if (translucent)
            PixelRows.Premultiply(pixels, scale);
        var first = line.Slice(half * 4, 4);
        var last = line.Slice((half + width - 1) * 4, 4);
        for (var p = 0; p < half; p++)
        {
            first.CopyTo(line[(p * 4)..]);
            last.CopyTo(line[((half + width + p) * 4)..]);
        }

        output.Clear();
        for (var k = 0; k < kernel.Length; k++)
            PixelRows.MultiplyAdd(line.Slice(k * 4, output.Length), kernel[k], output);
        return translucent;
    }
}
