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
        if (!TryProfile(span, filter, options, out var profile, out var convert))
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
            resize = new StreamingResize(decodedWidth, decodedHeight, storedWidth, storedHeight, (Codecs.Transforms.ResizeFilter)(int)filter, output: null,
                Geometry(sourceWidth, sourceHeight, scale));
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

    /// <summary>
    ///     The JPEG file of the thumbnail written to <paramref name="output" />, the decode, resize and encode in one pass (#988): the
    ///     resize's rows go to an encoder that holds one row of MCUs, so neither the decoded image nor the thumbnail exists whole. The
    ///     bytes are those <see cref="TryDecode" />'s thumbnail encodes to. False, with nothing written, where <see cref="TryDecode" /> is
    ///     false, and for an orientation that turns or mirrors the image, which needs the whole thumbnail to apply.
    /// </summary>
    public static bool TryEncodeJpeg(ReadOnlyMemory<byte> data, uint width, uint height, ResizeFilter filter, ImagingOptions options, byte quality,
        Stream output)
    {
        var span = data.Span;
        if (!TryProfile(span, filter, options, out var profile, out var convert) || ExifOrientation.Read(span) is >= 2 and <= 8)
            return false;

        var (sourceWidth, sourceHeight) = JpegDecoder.Identify(span);
        var scale = JpegDecoder.ScaleToCover(sourceWidth, sourceHeight, (int)width, (int)height);
        var (decodedWidth, decodedHeight) = JpegDecoder.DecodedSize(span, scale);

        // Optimised coding writes nothing before the last row: a file that fails to decode leaves the output untouched.
        using var encoder = new JpegRowEncoder((int)width, (int)height, output, quality, profile: convert ? null : profile);
        StreamingResize? resize = null;
        try
        {
            IRowSink sink = encoder;
            if (decodedWidth != (int)width || decodedHeight != (int)height)
            {
                sink = resize = new StreamingResize(decodedWidth, decodedHeight, (int)width, (int)height, (Codecs.Transforms.ResizeFilter)(int)filter, encoder,
                    Geometry(sourceWidth, sourceHeight, scale));
            }
            if (convert)
                SrgbConversion.TryConvertRgba8Rows(profile!, IntentMapping.ToIcc(options.RenderingIntent), options.BlackPointCompensation, sink, out sink);

            JpegDecoder.DecodeRows(data, scale, sink);
        }
        catch (ImageDecodeException e)
        {
            throw ImageDecoding.Failed(e);
        }
        finally
        {
            resize?.Dispose();
        }

        encoder.Finish();
        return true;
    }

    // The decoded rows on the image as stored: one pixel in `scale`, from its first edge. Rounded up, an odd side's last pixel covers some
    // of the padding past it, and the resize spans the stored image's sides, not the decoded ones (#1086).
    private static (AxisGeometry Horizontal, AxisGeometry Vertical) Geometry(int sourceWidth, int sourceHeight, JpegScale scale) =>
        (AxisGeometry.Reduced(sourceWidth, (int)scale), AxisGeometry.Reduced(sourceHeight, (int)scale));

    // A JPEG the managed decoder reads, a filter that streams, and a profile that stays or converts a row at a time.
    private static bool TryProfile(ReadOnlySpan<byte> span, ResizeFilter filter, ImagingOptions options, out IccProfile? profile, out bool convert)
    {
        profile = null;
        convert = false;
        if (filter == ResizeFilter.Nearest || !JpegDecoder.CanDecode(span))
            return false;

        try
        {
            profile = EmbeddedProfiles.FromJpeg(span);
        }
        catch (ImageDecodeException e)
        {
            throw ImageDecoding.Failed(e);
        }

        // A JPEG the managed decoder reads is RGBA, so a profile stays or converts as it would on the whole image.
        convert = profile is not null && !ImageDecoding.Keeps(options, profile, PixelFormat.Rgba8);
        return !convert || SrgbConversion.ConvertsRgba8Rows(profile!, IntentMapping.ToIcc(options.RenderingIntent));
    }
}
