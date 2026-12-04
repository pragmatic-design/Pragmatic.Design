using System.IO.Compression;
using System.Numerics;
using Pragmatic.Imaging.Codecs.Bmp;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.WebP;

namespace Pragmatic.Imaging.Codecs.Svg;

internal sealed partial class SvgRenderer
{
    // ASSUMPTION: an embedded SVG file compressed with gzip is a drawing, not a payload: sixteen mebibytes of XML is more
    // than any drawing an editor exports, and the bound keeps a small compressed stream from unpacking without end.
    private const int MaxInflatedBytes = 16 << 20;

    /// <summary>
    ///     An <c>image</c> element: what its <c>href</c> holds, when that is a <c>data:</c> URI, fitted into the viewport
    ///     its <c>x</c>, <c>y</c>, <c>width</c> and <c>height</c> give as its <c>preserveAspectRatio</c> says, and clipped
    ///     to it. A missing or <c>auto</c> width or height is the image's own, or keeps its aspect ratio. Any other
    ///     <c>href</c> names a file or a URL, which is never read: the element draws nothing. So does one whose data does
    ///     not decode.
    /// </summary>
    private void Image(SvgFrame frame, SvgState state)
    {
        // A clip path takes shapes, text and uses of them: an image in one adds nothing.
        if (_clipping || frame.Value("visibility")?.Trim() is "hidden" or "collapse")
            return;
        var opacity = Opacity(frame.Value("opacity"));
        if (opacity <= 0)
            return;
        using var picture = Embedded(frame);
        if (picture is null || ImageViewport(frame, state, picture) is not { } viewport)
            return;

        var toDevice = Fitted(frame, picture, viewport) * state.Transform;
        if (!Invertible(toDevice))
            return;
        var clipped = state.Canvas.ClippedBy(
            new VectorPath().AddRectangle(viewport.X, viewport.Y, viewport.Width, viewport.Height).Transform(state.Transform), FillRule.NonZero);
        try
        {
            if (picture.Raster is { } raster)
            {
                ChargePixels((long)raster.Width * raster.Height);
                Place(clipped, raster, toDevice, opacity);
                return;
            }

            // An SVG file drawn at the resolution it lands at, so it is not drawn small and then enlarged.
            var pixelWidth = Pixels(picture.Width * new Vector2(toDevice.M11, toDevice.M12).Length());
            var pixelHeight = Pixels(picture.Height * new Vector2(toDevice.M21, toDevice.M22).Length());
            using var drawn = SvgDecoder.RenderEmbedded(picture.Root!, picture.Sheets, picture.Width, picture.Height, pixelWidth, pixelHeight,
                new Vector2(pixelWidth / picture.Width, pixelHeight / picture.Height), _budget);
            Place(clipped, drawn, Matrix3x2.CreateScale(picture.Width / pixelWidth, picture.Height / pixelHeight) * toDevice, opacity);
        }
        finally
        {
            clipped.Dispose();
        }
    }

    // The image's rectangle, its pixels from the paint, laid over the canvas through its clips.
    private static void Place(SvgCanvas canvas, PixelBuffer image, Matrix3x2 toDevice, float opacity)
    {
        var outline = new VectorPath().AddRectangle(0, 0, image.Width, image.Height).Transform(toDevice);
        ImageDrawing.Fill(canvas.Target, outline, new SvgImagePaint(image, toDevice), FillRule.NonZero, opacity: opacity, clip: canvas.Mask);
    }

    // A size in pixels, at least one; one past what an image can hold is left to the budget to refuse.
    private static int Pixels(float size) => !(size > 1) ? 1 : size >= 1 << 30 ? 1 << 30 : (int)MathF.Ceiling(size);

    // From the image's own units (pixels, or the embedded file's user units) to the element's.
    private static Matrix3x2 Fitted(SvgFrame frame, SvgEmbeddedImage picture, SvgBox viewport) =>
        new SvgViewBox(0, 0, picture.Width, picture.Height).Fit(viewport.Width, viewport.Height, frame.Attribute("preserveAspectRatio"))
        * Matrix3x2.CreateTranslation(viewport.X, viewport.Y);

    /// <summary>The viewport the image is fitted into, in the element's user units; null when it has no area.</summary>
    private static SvgBox? ImageViewport(SvgFrame frame, SvgState state, SvgEmbeddedImage picture)
    {
        var x = Length(frame, state, "x", Axis.X, 0);
        var y = Length(frame, state, "y", Axis.Y, 0);
        var width = ImageLength(frame, state, "width", Axis.X);
        var height = ImageLength(frame, state, "height", Axis.Y);
        if (width is null && height is null)
            (width, height) = (picture.Width, picture.Height);
        else if (width is null)
            width = height * picture.Width / picture.Height;
        else if (height is null)
            height = width * picture.Height / picture.Width;
        return width > 0 && height > 0 && float.IsFinite(width.Value) && float.IsFinite(height.Value)
            ? new SvgBox(x, y, width.Value, height.Value)
            : null;
    }

    // A width or height that is given and parses; null otherwise, auto among them, which is no length.
    private static float? ImageLength(SvgFrame frame, SvgState state, string name, Axis axis)
    {
        var length = Length(frame, state, name, axis, float.NaN);
        return float.IsNaN(length) ? null : length;
    }

    /// <summary>
    ///     What the element's data URI holds, told by its bytes and not by its media type: PNG, JPEG, GIF, WebP or BMP, or an
    ///     SVG file, gzip-compressed or not. Null when it is not a data URI, holds none of those, or does not decode.
    /// </summary>
    /// <exception cref="ImageDecodeException">The raster's pixels are past what the file may still hold.</exception>
    private SvgEmbeddedImage? Embedded(SvgFrame frame)
    {
        if (SvgDataUri.Bytes(frame.Attribute("href")) is not { Length: > 0 } bytes)
            return null;
        if (RasterCodec(bytes) is var (identify, decode))
        {
            if (!Decodes(() => identify(bytes), out var size))
                return null;
            var (width, height) = size;
            // Counted before the pixels are allocated, and outside the catch: a file past its bound is refused, not drawn
            // without the image. The decoded image, and its copy in 8-bit RGBA when it is deeper.
            ChargePixels(2L * width * height);
            return Decodes(() => decode(bytes), out var decoded) ? SvgEmbeddedImage.FromRaster(Rgba(decoded)) : null;
        }

        var text = bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x1F, 0x8B]) ? Inflated(bytes) : bytes;
        if (text is null || !SvgDecoder.IsSvg(text) || !Decodes(() => SvgXmlReader.Read(text), out var read))
            return null;
        var (root, sheets) = read;
        var (intrinsicWidth, intrinsicHeight) = SvgDecoder.Size(root);
        return intrinsicWidth > 0 && intrinsicHeight > 0 && float.IsFinite(intrinsicWidth) && float.IsFinite(intrinsicHeight)
            ? SvgEmbeddedImage.FromSvg(root, sheets, intrinsicWidth, intrinsicHeight)
            : null;
    }

    // Whether a decoding step succeeds, and what it returns. Bytes that do not decode draw the image as one that is not
    // there, as a browser draws a broken one. Only decoding is inside: a bound the file crosses is never caught here.
    private static bool Decodes<T>(Func<T> step, out T value)
    {
        try
        {
            value = step();
            return true;
        }
        catch (ImageDecodeException)
        {
            value = default!;
            return false;
        }
    }

    // How to read the size of, and decode, the raster format the bytes start with; null when they start with none.
    private static (Func<byte[], (int Width, int Height)> Identify, Func<byte[], PixelBuffer> Decode)? RasterCodec(byte[] bytes)
    {
        var span = bytes.AsSpan();
        if (span.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]))
            return (b => PngDecoder.Identify(b), b => PngDecoder.Decode(b));
        if (span.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]))
            return (b => JpegDecoder.Identify(b), b => JpegDecoder.Decode(b));
        if (span.StartsWith("GIF8"u8))
            return (b => GifDecoder.Identify(b), b => GifDecoder.Decode(b));
        if (span.Length >= 12 && span.StartsWith("RIFF"u8) && span[8..12].SequenceEqual("WEBP"u8))
            return (b => WebPDecoder.Identify(b), b => WebPDecoder.Decode(b));
        if (span.StartsWith("BM"u8))
            return (b => BmpDecoder.Identify(b), b => BmpDecoder.Decode(b));
        return null;
    }

    private static PixelBuffer Rgba(PixelBuffer decoded)
    {
        var rgba = PixelConversion.ToRgba8(decoded);
        if (!ReferenceEquals(rgba, decoded))
            decoded.Dispose();
        return rgba;
    }

    // The bytes gzip unpacks to; null when they unpack past the bound.
    private static byte[]? Inflated(byte[] bytes)
    {
        using var gzip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        try
        {
            while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + read > MaxInflatedBytes)
                    return null;
                output.Write(buffer, 0, read);
            }
        }
        catch (InvalidDataException)
        {
            // A stream that is not gzip after all holds no image.
            return null;
        }

        return output.ToArray();
    }
}
