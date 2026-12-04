using System.Globalization;
using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

internal sealed partial class SvgRenderer
{
    // What a filter property leaves the element: no filter, a filter element, or a reference that names none, which
    // leaves nothing drawn.
    private enum FilterUse
    {
        None,
        Filter,
        Invalid,
    }

    private (FilterUse Use, SvgElement? Filter) Filtered(SvgFrame frame)
    {
        if (!frame.Element.Specified.TryGetValue("filter", out var text) || text.Trim() is "none" or "")
            return (FilterUse.None, null);
        return Named(frame.Element, "filter", "filter") is { } filter ? (FilterUse.Filter, filter) : (FilterUse.Invalid, null);
    }

    /// <summary>
    ///     Replaces the element's layer with what the filter makes of it: its primitives applied in turn inside the filter
    ///     region, in linear RGB unless <c>color-interpolation-filters</c> says sRGB, the last one's result kept. Only
    ///     <c>feGaussianBlur</c> is drawn, on the source graphic, its alpha or an earlier result; a filter with any other
    ///     primitive, with none, or whose region is empty leaves nothing.
    /// </summary>
    private void Filter(SvgElement filter, SvgFrame element, SvgState state, PixelBuffer target)
    {
        var filterFrame = DocumentFrame(filter);
        var box = Bounds(element, state);
        var regionInBox = !string.Equals(filter.Attribute("filterUnits")?.Trim(), "userSpaceOnUse", StringComparison.Ordinal);
        var primitivesInBox = string.Equals(filter.Attribute("primitiveUnits")?.Trim(), "objectBoundingBox", StringComparison.Ordinal);
        var primitives = filter.Children.Where(c => c.Name.StartsWith("fe", StringComparison.Ordinal)).ToList();
        if (primitives.Count == 0 || primitives.Any(p => p.Name != "feGaussianBlur")
            || ((regionInBox || primitivesInBox) && box is not { HasArea: true })
            || Region(filterFrame, state, regionInBox ? box : null) is not { HasArea: true } region
            || DeviceRect(region, state.Transform, target) is not { } rect)
        {
            SvgCoverage.None(target);
            return;
        }

        // A float pixel is four times a layer's byte pixel: each image the filter holds is charged as four layers' worth.
        var charge = 4L * Width(rect) * Height(rect);
        ChargePixels(charge);
        var source = Read(target, rect);
        var results = new Dictionary<string, float[]>(StringComparer.Ordinal);
        float[]? last = null;
        var scaleX = new Vector2(state.Transform.M11, state.Transform.M12).Length();
        var scaleY = new Vector2(state.Transform.M21, state.Transform.M22).Length();
        foreach (var primitive in primitives)
        {
            var input = primitive.Attribute("in")?.Trim() switch
            {
                "SourceGraphic" => source,
                "SourceAlpha" => Alpha(source),
                { } name when results.TryGetValue(name, out var named) => named,
                _ => last ?? source,
            };
            // The output, and the blur's scratch image.
            ChargePixels(2 * charge);
            var output = (float[])input.Clone();
            var linear = new SvgFrame(primitive, filterFrame).Value("color-interpolation-filters")?.Trim() is not "sRGB";
            var (x, y) = Deviation(primitive.Attribute("stdDeviation"));
            if (primitivesInBox)
            {
                x *= box!.Value.Width;
                y *= box.Value.Height;
            }

            if (linear)
                ToLinear(output);
            SvgBlur.Blur(output, Width(rect), Height(rect), x * scaleX, y * scaleY);
            if (linear)
                ToSrgb(output);
            if (primitive.Attribute("result")?.Trim() is { Length: > 0 } result)
                results[result] = output;
            last = output;
        }

        Write(target, rect, last!);
    }

    // The standard deviations of a blur, x and y: one number for both, or two. None, a negative one, or more than two is
    // no blur at all, as the references draw it.
    private static (float X, float Y) Deviation(string? text)
    {
        var words = text?.Split([' ', ',', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (words.Length is 0 or > 2)
            return (0, 0);
        var values = new float[words.Length];
        for (var i = 0; i < words.Length; i++)
        {
            if (!float.TryParse(words[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) || !float.IsFinite(values[i]) || values[i] < 0)
                return (0, 0);
        }

        return (values[0], values[^1]);
    }

    // The pixels a region covers once transformed, whole pixels, within the image; null when none.
    private static PixelRectangle? DeviceRect(SvgBox region, Matrix3x2 transform, PixelBuffer target)
    {
        var corners = new[]
        {
            Vector2.Transform(new Vector2(region.X, region.Y), transform),
            Vector2.Transform(new Vector2(region.X + region.Width, region.Y), transform),
            Vector2.Transform(new Vector2(region.X, region.Y + region.Height), transform),
            Vector2.Transform(new Vector2(region.X + region.Width, region.Y + region.Height), transform),
        };
        var left = Math.Max(0, (int)MathF.Floor(corners.Min(c => c.X)));
        var top = Math.Max(0, (int)MathF.Floor(corners.Min(c => c.Y)));
        var right = Math.Min(target.Width, (int)MathF.Ceiling(corners.Max(c => c.X)));
        var bottom = Math.Min(target.Height, (int)MathF.Ceiling(corners.Max(c => c.Y)));
        return right > left && bottom > top ? new PixelRectangle(left, top, right, bottom) : null;
    }

    // The rectangle's pixels as premultiplied floats from 0 to 1.
    private static float[] Read(PixelBuffer target, PixelRectangle rect)
    {
        var pixels = new float[Width(rect) * Height(rect) * 4];
        for (var y = 0; y < Height(rect); y++)
        {
            var row = target.Row(rect.Top + y).Slice(rect.Left * 4, Width(rect) * 4);
            for (var x = 0; x < row.Length; x += 4)
            {
                var a = row[x + 3] / 255f;
                var o = y * Width(rect) * 4 + x;
                pixels[o] = row[x] / 255f * a;
                pixels[o + 1] = row[x + 1] / 255f * a;
                pixels[o + 2] = row[x + 2] / 255f * a;
                pixels[o + 3] = a;
            }
        }

        return pixels;
    }

    // The filter's result as the layer: the rectangle's pixels from it, every pixel outside it cleared.
    private static void Write(PixelBuffer target, PixelRectangle rect, float[] pixels)
    {
        target.Pixels.Clear();
        for (var y = 0; y < Height(rect); y++)
        {
            var row = target.Row(rect.Top + y).Slice(rect.Left * 4, Width(rect) * 4);
            for (var x = 0; x < row.Length; x += 4)
            {
                var o = y * Width(rect) * 4 + x;
                var a = Math.Clamp(pixels[o + 3], 0, 1);
                if (a <= 0)
                    continue;
                for (var c = 0; c < 3; c++)
                    row[x + c] = (byte)MathF.Round(Math.Clamp(pixels[o + c] / a, 0, 1) * 255);
                row[x + 3] = (byte)MathF.Round(a * 255);
            }
        }
    }

    private static int Width(PixelRectangle rect) => rect.Right - rect.Left;

    private static int Height(PixelRectangle rect) => rect.Bottom - rect.Top;

    private static float[] Alpha(float[] source)
    {
        var alpha = new float[source.Length];
        for (var i = 3; i < source.Length; i += 4)
            alpha[i] = source[i];
        return alpha;
    }

    private static void ToLinear(float[] pixels) => Convert(pixels, c => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f));

    private static void ToSrgb(float[] pixels) => Convert(pixels, c => c <= 0.0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1 / 2.4f) - 0.055f);

    // Each colour channel, unpremultiplied, through the function, then premultiplied again.
    private static void Convert(float[] pixels, Func<float, float> channel)
    {
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var a = pixels[i + 3];
            if (a <= 0)
                continue;
            for (var c = 0; c < 3; c++)
                pixels[i + c] = channel(Math.Clamp(pixels[i + c] / a, 0, 1)) * a;
        }
    }
}
