using System.Buffers;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Imaging.Engine;

namespace Pragmatic.Imaging;

public sealed partial class ImagePipeline
{
    /// <summary>
    /// Load an image already reduced to fit within the bounds, as <see cref="Load(byte[], ImagingOptions?)" /> followed by
    /// <see cref="Thumbnail" /> would, at a fraction of the memory: a JPEG is decoded at the largest reduction its DCT allows
    /// that still covers the thumbnail, and only the rest is resized.
    /// </summary>
    /// <remarks>
    /// The thumbnail has the size <see cref="Thumbnail" /> gives, exactly. Its pixels are not those of the full decode resized:
    /// the DCT's reduction averages blocks where the filter weighs neighbours, and the two agree within what the tests state.
    /// Formats other than JPEG are decoded whole and then resized, as <see cref="Thumbnail" /> does.
    /// </remarks>
    public static ImagePipeline LoadThumbnail(byte[] data, uint maxWidth, uint maxHeight, ResizeFilter filter = ResizeFilter.Lanczos3,
        bool allowUpscale = false, ImagingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return LoadThumbnail((ReadOnlyMemory<byte>)data, maxWidth, maxHeight, filter, allowUpscale, options);
    }

    /// <summary>Load an image already reduced to fit within the bounds (see <see cref="LoadThumbnail(byte[], uint, uint, ResizeFilter, bool, ImagingOptions?)" />).</summary>
    public static ImagePipeline LoadThumbnail(ReadOnlySpan<byte> data, uint maxWidth, uint maxHeight, ResizeFilter filter = ResizeFilter.Lanczos3,
        bool allowUpscale = false, ImagingOptions? options = null)
    {
        unsafe
        {
            fixed (byte* pointer = data)
            {
                using var memory = new PinnedMemory(pointer, data.Length);
                return LoadThumbnail(memory.Memory, maxWidth, maxHeight, filter, allowUpscale, options);
            }
        }
    }

    /// <summary>Load an image from a stream, already reduced to fit within the bounds (see <see cref="LoadThumbnail(byte[], uint, uint, ResizeFilter, bool, ImagingOptions?)" />).</summary>
    /// <remarks>Reads into a rented buffer, as <see cref="Load(Stream, ImagingOptions?)" /> does.</remarks>
    public static ImagePipeline LoadThumbnail(Stream stream, uint maxWidth, uint maxHeight, ResizeFilter filter = ResizeFilter.Lanczos3,
        bool allowUpscale = false, ImagingOptions? options = null)
    {
        options ??= ImagingOptions.Default;
        var buffer = RentedStreamReader.Read(stream, options.MaxInputBytes, overLimitThrows: true, out var length);
        try
        {
            return LoadThumbnail(buffer.AsMemory(0, length), maxWidth, maxHeight, filter, allowUpscale, options);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// The path of <see cref="Load(ReadOnlyMemory{byte}, ImagingOptions?)" />, with the thumbnail's size known before the pixels: the
    /// limits are checked against the whole image, as a load checks them, and the decode reduces as far as the thumbnail allows. A JPEG
    /// the managed decoder reads goes through rows to the thumbnail (<see cref="JpegThumbnailDecoding" />) and its decoded image never
    /// exists whole; any other file is decoded whole and resized.
    /// </summary>
    private static ImagePipeline LoadThumbnail(ReadOnlyMemory<byte> data, uint maxWidth, uint maxHeight, ResizeFilter filter, bool allowUpscale,
        ImagingOptions? options)
    {
        options ??= ImagingOptions.Default;
        var (info, width, height) = PlanThumbnail(data, maxWidth, maxHeight, filter, allowUpscale, options);
        return LoadThumbnail(data, info, width, height, filter, options);
    }

    /// <summary>
    ///     The thumbnail's file in <paramref name="format" />, as <c>LoadThumbnail(…).Encode(format, quality)</c> writes it. A JPEG into a
    ///     JPEG, the managed decoder reading it and no orientation to apply, is decoded, resized and encoded in one pass
    ///     (<see cref="JpegThumbnailDecoding.TryEncodeJpeg" />): the same bytes, and no thumbnail held whole.
    /// </summary>
    internal static byte[] EncodeThumbnail(ReadOnlyMemory<byte> data, uint maxWidth, uint maxHeight, ResizeFilter filter, ImagingOptions? options,
        ImageFormat format, byte quality)
    {
        options ??= ImagingOptions.Default;
        var (info, width, height) = PlanThumbnail(data, maxWidth, maxHeight, filter, allowUpscale: false, options);
        if (format == ImageFormat.Jpeg && info.Format == ImageFormat.Jpeg)
        {
            using var output = new MemoryStream();
            if (JpegThumbnailDecoding.TryEncodeJpeg(data, width, height, filter, options, quality, output))
                return output.ToArray();
        }

        using var pipeline = LoadThumbnail(data, info, width, height, filter, options);
        return pipeline.Encode(format, quality);
    }

    // What a load checks before any pixel, and the thumbnail's size.
    private static (ImageInfo Info, uint Width, uint Height) PlanThumbnail(ReadOnlyMemory<byte> data, uint maxWidth, uint maxHeight, ResizeFilter filter,
        bool allowUpscale, ImagingOptions options)
    {
        options.ValidateInput(data.Length);

        var info = ImageDecoding.Identify(data.Span);
        options.ValidateDecoded(info.Width, info.Height);
        options.ValidateFormat(info.Format);
        var (width, height) = ThumbnailSize(info.Width, info.Height, maxWidth, maxHeight, allowUpscale);
        if (!Enum.IsDefined(filter))
            throw new ArgumentOutOfRangeException(nameof(filter), filter, "Not a resize filter.");
        return (info, width, height);
    }

    private static ImagePipeline LoadThumbnail(ReadOnlyMemory<byte> data, ImageInfo info, uint width, uint height, ResizeFilter filter, ImagingOptions options)
    {
        if (info.Format == ImageFormat.Jpeg && JpegThumbnailDecoding.TryDecode(data, width, height, filter, options, out var thumbnail, out var kept))
            return new ImagePipeline(thumbnail!, kept, IntentMapping.ToIcc(options.RenderingIntent), options.BlackPointCompensation);

        var scale = info.Format == ImageFormat.Jpeg ? JpegScaleFor(data.Span, width, height) : JpegScale.Full;
        var image = ImageDecoding.Decode(data, info.Format, options, out var profile, scale);
        if (scale != JpegScale.Full && JpegDecoder.CanDecode(data.Span) && (image.Width != (int)width || image.Height != (int)height))
        {
            // A reduced decode is resized where it sits on the image, as the banded thumbnail resizes it (#1086).
            using var reduced = image;
            image = Codecs.Transforms.Resampler.Resize(reduced, ReducedGeometry(data.Span, scale), (int)width, (int)height,
                (Codecs.Transforms.ResizeFilter)(int)filter);
        }

        var pipeline = new ImagePipeline(image, profile, IntentMapping.ToIcc(options.RenderingIntent), options.BlackPointCompensation);
        try
        {
            return pipeline.Width == width && pipeline.Height == height ? pipeline : pipeline.Resize(width, height, filter);
        }
        catch
        {
            pipeline.Dispose();
            throw;
        }
    }

    // The reduced decode, as shown, on the image as shown: the stored image's axes at one pixel in `scale`, oriented as the decode is.
    private static (Codecs.Transforms.AxisGeometry, Codecs.Transforms.AxisGeometry) ReducedGeometry(ReadOnlySpan<byte> data, JpegScale scale)
    {
        var (storedWidth, storedHeight) = JpegDecoder.Identify(data);
        var (decodedWidth, decodedHeight) = JpegDecoder.DecodedSize(data, scale);
        var stored = (Codecs.Transforms.AxisGeometry.Reduced(storedWidth, (int)scale), Codecs.Transforms.AxisGeometry.Reduced(storedHeight, (int)scale));
        return ExifOrientation.Apply(stored, decodedWidth, decodedHeight, ExifOrientation.Read(data));
    }

    // The reduction is chosen on the image as stored: the thumbnail's size is the shown one, which an EXIF orientation that swaps the
    // axes turns, so it is turned back to compare like with like.
    private static JpegScale JpegScaleFor(ReadOnlySpan<byte> data, uint width, uint height)
    {
        var (storedWidth, storedHeight) = JpegDecoder.Identify(data);
        var (coverWidth, coverHeight) = ExifOrientation.SwapsAxes(ExifOrientation.Read(data)) ? ((int)height, (int)width) : ((int)width, (int)height);
        return JpegDecoder.ScaleToCover(storedWidth, storedHeight, coverWidth, coverHeight);
    }
}
