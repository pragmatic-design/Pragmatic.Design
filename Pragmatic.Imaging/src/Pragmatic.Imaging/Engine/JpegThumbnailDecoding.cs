using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Color;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Engine;

/// <summary>
///     A JPEG's thumbnail without its decoded image ever existing whole (#988): the decoder hands its RGBA rows, at the DCT reduction that
///     covers the thumbnail, through the sRGB conversion when the file's profile asks for one, to a resize that keeps a pair of rows or its
///     kernel's window; the EXIF orientation is applied to the thumbnail at the end. A sequential file is decoded a row of MCUs at a time,
///     its component planes three of them tall; a progressive one keeps whole planes, since no block is final before its last scan. The
///     resize works on the image as stored, so for an
///     orientation other than 1 the pixels are not those of the whole-image path, which orients before it resizes: the same size, and the
///     same picture within the thumbnail tests' thresholds.
/// </summary>
internal static class JpegThumbnailDecoding
{
    /// <summary>
    ///     The thumbnail of <paramref name="width" /> × <paramref name="height" /> (as shown), or false, with nothing allocated, when this
    ///     file takes the whole-image path: a JPEG the managed decoder does not read, nearest-neighbour resizing, or a grey or table profile
    ///     to convert, which converts the whole image.
    /// </summary>
    public static bool TryDecode(ReadOnlyMemory<byte> data, uint width, uint height, ResizeFilter filter, ImagingOptions options,
        out PixelBuffer? thumbnail, out IccProfile? kept)
    {
        thumbnail = null;
        kept = null;
        var span = data.Span;
        if (filter == ResizeFilter.Nearest || !JpegDecoder.CanDecode(span))
            return false;

        IccProfile? profile;
        try
        {
            profile = EmbeddedProfiles.FromJpeg(span);
        }
        catch (ImageDecodeException e)
        {
            throw ImageDecoding.Failed(e);
        }

        // A JPEG the managed decoder reads is RGBA, so a profile stays or converts as it would on the whole image.
        var convert = profile is not null && !ImageDecoding.Keeps(options, profile, PixelFormat.Rgba8);
        if (convert && !SrgbConversion.ConvertsRgba8Rows(profile!, IntentMapping.ToIcc(options.RenderingIntent)))
            return false;

        var orientation = ExifOrientation.Read(span);
        var (storedWidth, storedHeight) = ExifOrientation.SwapsAxes(orientation) ? ((int)height, (int)width) : ((int)width, (int)height);
        var (sourceWidth, sourceHeight) = JpegDecoder.Identify(span);
        var scale = JpegDecoder.ScaleToCover(sourceWidth, sourceHeight, storedWidth, storedHeight);
        var (decodedWidth, decodedHeight) = JpegDecoder.DecodedSize(span, scale);

        StreamingResize? resize = null;
        PixelBuffer destination;
        IRowSink sink;
        if (decodedWidth == storedWidth && decodedHeight == storedHeight)
        {
            destination = new PixelBuffer(storedWidth, storedHeight);
            sink = new BufferRowSink(destination);
        }
        else
        {
            resize = new StreamingResize(decodedWidth, decodedHeight, storedWidth, storedHeight, (Codecs.Transforms.ResizeFilter)(int)filter);
            destination = resize.Destination;
            sink = resize;
        }

        try
        {
            if (convert)
                SrgbConversion.TryConvertRgba8Rows(profile!, IntentMapping.ToIcc(options.RenderingIntent), options.BlackPointCompensation, sink, out sink);
            else
                kept = profile;

            JpegDecoder.DecodeRows(data, scale, sink);
        }
        catch (ImageDecodeException e)
        {
            destination.Dispose();
            throw ImageDecoding.Failed(e);
        }
        catch
        {
            destination.Dispose();
            throw;
        }
        finally
        {
            resize?.Dispose();
        }

        thumbnail = ExifOrientation.Apply(destination, orientation);
        return true;
    }
}
