using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     Renders an SVG file: its size, as the root's <c>width</c>, <c>height</c> and <c>viewBox</c> give it, and its
///     pixels at that size or at another.
/// </summary>
/// <remarks>
///     What is drawn is the static subset of SVG 1.1 and 2 the issue scoped: structure, shapes and paths, fills and
///     strokes of a colour or a gradient, opacity, clip paths and masks, CSS, text in Noto Sans whatever font it names,
///     filters of <c>feGaussianBlur</c> alone, and images held in a <c>data:</c> URI. Nothing outside the bytes is ever
///     read: an external image, font or style sheet is not fetched. A file whose drawing would exceed
///     <see cref="MaxElementsDrawn" /> elements, such as one whose <c>use</c> elements multiply each other, or whose
///     layers would exceed <see cref="MaxLayerPixels" /> pixels, is refused rather than drawn for as long as it asks;
///     the files it embeds count against the same bounds.
/// </remarks>
public static class SvgDecoder
{
    /// <summary>The elements one file may draw, counting each time a <c>use</c> draws one again.</summary>
    // ASSUMPTION: a bound that no hand-drawn or exported file reaches and that a file of nested uses reaches at once.
    public const int MaxElementsDrawn = 100_000;

    /// <summary>
    ///     The pixels of all the layers one file may draw on, counted at the size it is drawn at: a group with an opacity, an
    ///     element with a clip path, a mask or a filter, and each clip path and mask, takes a layer the size of the image; an
    ///     embedded image counts its pixels too.
    /// </summary>
    // ASSUMPTION: about a second of layers. A thousand at a million pixels, sixty-four at sixteen million: more than the
    // groups of a drawing exported from an editor, and far fewer than the elements a file may draw, each of which could
    // otherwise ask for one.
    public const long MaxLayerPixels = 1L << 30;

    // An SVG file is text: the signature is the root element, after what XML allows before it.
    private const int SniffLength = 4096;

    /// <summary>
    ///     Whether the bytes start as an SVG file: an optional byte-order mark, white space, an XML declaration, comments,
    ///     processing instructions and a document type, then an <c>svg</c> element, with or without a prefix.
    /// </summary>
    public static bool IsSvg(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
            data = data[3..];
        data = data[..Math.Min(data.Length, SniffLength)];
        var i = 0;
        while (true)
        {
            while (i < data.Length && data[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
                i++;
            if (i >= data.Length || data[i] != '<')
                return false;
            var rest = data[i..];
            if (rest.StartsWith("<?"u8))
                i = After(data, i, "?>"u8);
            else if (rest.StartsWith("<!--"u8))
                i = After(data, i, "-->"u8);
            else if (rest.StartsWith("<!DOCTYPE"u8))
                i = AfterDoctype(data, i);
            else
                return RootIsSvg(rest[1..]);
            if (i < 0)
                return false;
        }
    }

    private static int After(ReadOnlySpan<byte> data, int start, ReadOnlySpan<byte> end)
    {
        var at = data[start..].IndexOf(end);
        return at < 0 ? -1 : start + at + end.Length;
    }

    // A document type ends at the first '>' outside its internal subset's brackets.
    private static int AfterDoctype(ReadOnlySpan<byte> data, int start)
    {
        var depth = 0;
        for (var i = start; i < data.Length; i++)
        {
            if (data[i] == '[')
                depth++;
            else if (data[i] == ']')
                depth--;
            else if (data[i] == '>' && depth <= 0)
                return i + 1;
        }

        return -1;
    }

    private static bool RootIsSvg(ReadOnlySpan<byte> name)
    {
        var end = 0;
        while (end < name.Length && name[end] is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'>' or (byte)'/'))
            end++;
        var qualified = name[..end];
        var colon = qualified.IndexOf((byte)':');
        return qualified[(colon + 1)..].SequenceEqual("svg"u8);
    }

    /// <summary>The size the file asks to be drawn at, in pixels, rounded up.</summary>
    /// <exception cref="ImageDecodeException">The file is not SVG, or not well-formed.</exception>
    public static (int Width, int Height) Identify(ReadOnlySpan<byte> data)
    {
        var (root, _) = SvgXmlReader.Read(data);
        var (width, height) = Size(root);
        return (Pixels(width), Pixels(height));
    }

    /// <summary>The file drawn at the size it asks for: one user unit of the root to a pixel, the image rounded up to whole pixels.</summary>
    public static PixelBuffer Decode(ReadOnlySpan<byte> data)
    {
        var (root, sheets) = SvgXmlReader.Read(data);
        var (width, height) = Size(root);
        return Render(root, sheets, width, height, Pixels(width), Pixels(height), Vector2.One, Budget());
    }

    /// <summary>The file drawn to fill <paramref name="width" /> by <paramref name="height" /> pixels, its size scaled along each axis to them.</summary>
    public static PixelBuffer Decode(ReadOnlySpan<byte> data, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var (root, sheets) = SvgXmlReader.Read(data);
        var (intrinsicWidth, intrinsicHeight) = Size(root);
        return Render(root, sheets, intrinsicWidth, intrinsicHeight, width, height,
            new Vector2(width / intrinsicWidth, height / intrinsicHeight), Budget());
    }

    private static SvgBudget Budget() => new(MaxElementsDrawn, MaxLayerPixels);

    /// <summary>
    ///     A file another embeds, drawn at <paramref name="pixelsPerUnit" /> into <paramref name="pixelWidth" /> by
    ///     <paramref name="pixelHeight" /> pixels, against what is left of the embedding file's budget.
    /// </summary>
    internal static PixelBuffer RenderEmbedded(SvgElement root, List<string> sheets, float width, float height, int pixelWidth, int pixelHeight,
        Vector2 pixelsPerUnit, SvgBudget budget)
    {
        budget.Charge((long)pixelWidth * pixelHeight);
        return Render(root, sheets, width, height, pixelWidth, pixelHeight, pixelsPerUnit, budget);
    }

    private static PixelBuffer Render(SvgElement root, List<string> sheets, float width, float height, int pixelWidth, int pixelHeight,
        Vector2 pixelsPerUnit, SvgBudget budget)
    {
        SvgCascade.Apply(root, sheets);
        var image = new PixelBuffer(pixelWidth, pixelHeight);
        try
        {
            image.Pixels.Clear();
            // A drawing of no size draws nothing, as SVG says of a width or height of zero.
            if (!(width > 0) || !(height > 0))
                return image;
            using var canvas = new SvgCanvas(image, []);
            var frame = new SvgFrame(root, null);
            var scale = Matrix3x2.CreateScale(pixelsPerUnit);
            var viewBox = SvgViewBox.Parse(root.Attribute("viewBox"));
            var transform = viewBox is { } box ? box.Fit(width, height, root.Attribute("preserveAspectRatio")) * scale : scale;
            var state = new SvgState(transform, canvas, viewBox?.Width ?? width, viewBox?.Height ?? height);
            new SvgRenderer(root, budget).RenderRoot(frame, state);
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     The root's size in user units. A width or height given as a length is that length; a percentage, or none, is
    ///     that share of the viewBox's size, or of 100 without one. When only one is a length and there is a viewBox, the
    ///     other keeps its aspect ratio.
    /// </summary>
    internal static (float Width, float Height) Size(SvgElement root)
    {
        var viewBox = SvgViewBox.Parse(root.Attribute("viewBox"));
        var width = Absolute(root.Attribute("width"));
        var height = Absolute(root.Attribute("height"));
        if (viewBox is { } box)
        {
            if (width is { } w && height is null)
                height = w * box.Height / box.Width;
            else if (height is { } h && width is null)
                width = h * box.Width / box.Height;
        }

        return (width ?? Percent(root.Attribute("width"), viewBox?.Width ?? 100),
            height ?? Percent(root.Attribute("height"), viewBox?.Height ?? 100));
    }

    // A length that is not a percentage; zero or below is a drawing of no size.
    private static float? Absolute(string? text) =>
        SvgLength.Parse(text) is { Unit: not SvgUnit.Percent } length ? Math.Max(0, length.Resolve(16, 0)) : null;

    private static float Percent(string? text, float whole) =>
        SvgLength.Parse(text) is { Unit: SvgUnit.Percent } length && length.Value > 0 ? whole * length.Value / 100 : whole;

    private static int Pixels(float size)
    {
        if (!float.IsFinite(size) || size > int.MaxValue || size <= 0)
            throw new ImageDecodeException($"SVG: the size {size} is not one an image can have.");
        return Math.Max(1, (int)MathF.Ceiling(size));
    }
}
