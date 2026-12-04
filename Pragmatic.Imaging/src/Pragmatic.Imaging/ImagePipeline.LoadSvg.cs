using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Svg;
using Pragmatic.Imaging.Engine;

namespace Pragmatic.Imaging;

public sealed partial class ImagePipeline
{
    /// <summary>
    ///     Draw an SVG file at <paramref name="width" /> by <paramref name="height" /> pixels: the drawing's own size scaled
    ///     along each axis to fill them, sharp at any size, where <see cref="Load(byte[], ImagingOptions?)" /> draws it at
    ///     the size the file asks for.
    /// </summary>
    /// <param name="data">The SVG file.</param>
    /// <param name="width">The width to draw at, in pixels.</param>
    /// <param name="height">The height to draw at, in pixels.</param>
    /// <param name="options">Safety limits, checked against the size asked for. Defaults to <see cref="ImagingOptions.Default" />.</param>
    /// <exception cref="ImagingException">The bytes are not an SVG file, or one this library cannot draw; or a limit is exceeded.</exception>
    public static ImagePipeline LoadSvg(ReadOnlySpan<byte> data, int width, int height, ImagingOptions? options = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        options ??= ImagingOptions.Default;
        options.ValidateInput(data.Length);
        if (!SvgDecoder.IsSvg(data))
            throw new ImagingException("The bytes are not an SVG file.", ImagingError.UnsupportedFormat);
        options.ValidateDecoded((uint)width, (uint)height);
        options.ValidateFormat(ImageFormat.Svg);
        try
        {
            return new ImagePipeline(SvgDecoder.Decode(data, width, height));
        }
        catch (ImageDecodeException e)
        {
            throw ImageDecoding.Failed(e);
        }
    }
}
