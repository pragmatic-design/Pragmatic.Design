using System.IO.Compression;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Color;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Imaging.Engine;

namespace Pragmatic.Imaging;

/// <summary>
/// Fluent pipeline for image processing operations.
/// Thread-unsafe: do not share across threads. Always use with <c>using</c>.
/// <code>
/// using var result = ImagePipeline
///     .Load(imageBytes)
///     .Resize(800, 600)
///     .Grayscale()
///     .Encode(ImageFormat.WebP, quality: 80);
/// </code>
/// </summary>
/// <remarks>
/// Every operation runs managed, on pixels in native memory that the garbage collector does not move or
/// count. PNG and JPEG are decoded and encoded managed too; the other formats go through the native
/// library at load and encode, and nowhere else.
/// </remarks>
public sealed partial class ImagePipeline : IDisposable, IAsyncDisposable
{
    private PixelBuffer _image;
    private bool _disposed;

    // The profile the pixels are in, kept by ColorProfileHandling.Keep; null when they are sRGB. The intent and
    // black-point compensation are the load's, for an encode that converts a copy to sRGB.
    private readonly IccProfile? _profile;
    private readonly IccRenderingIntent _intent;
    private readonly bool _blackPointCompensation;

    private ImagePipeline(PixelBuffer image, IccProfile? profile = null, IccRenderingIntent intent = IccRenderingIntent.RelativeColorimetric,
        bool blackPointCompensation = false)
    {
        _image = image;
        _profile = profile;
        _intent = intent;
        _blackPointCompensation = blackPointCompensation;
    }

    private KeptProfile? Kept => _profile is null ? null : new KeptProfile(_profile, _intent, _blackPointCompensation);

    /// <summary>Current image width.</summary>
    public uint Width { get { ThrowIfDisposed(); return (uint)_image.Width; } }

    /// <summary>Current image height.</summary>
    public uint Height { get { ThrowIfDisposed(); return (uint)_image.Height; } }

    // --- Transform operations ---

    /// <summary>Resize the image to the specified dimensions.</summary>
    public ImagePipeline Resize(uint width, uint height, ResizeFilter filter = ResizeFilter.Lanczos3)
    {
        ThrowIfDisposed();
        if (width == 0 || height == 0)
            throw new ArgumentException("Resize dimensions must be greater than zero.");
        if (!Enum.IsDefined(filter))
            throw new ArgumentOutOfRangeException(nameof(filter), filter, "Not a resize filter.");

        Replace(Resampler.Resize(_image, Dimension(width), Dimension(height), (Codecs.Transforms.ResizeFilter)(int)filter));
        return this;
    }

    /// <summary>
    /// Resize the image to fit within the given bounds while preserving aspect ratio.
    /// Never upscales: an image already smaller than the bounds is returned at its
    /// original size (unless <paramref name="allowUpscale"/> is true).
    /// </summary>
    public ImagePipeline Thumbnail(uint maxWidth, uint maxHeight, ResizeFilter filter = ResizeFilter.Lanczos3, bool allowUpscale = false)
    {
        ThrowIfDisposed();
        var (newW, newH) = ThumbnailSize(Width, Height, maxWidth, maxHeight, allowUpscale);
        return Resize(newW, newH, filter);
    }

    /// <summary>The size <see cref="Thumbnail" /> resizes to; <see cref="LoadThumbnail(byte[], uint, uint, ResizeFilter, bool, ImagingOptions?)" /> uses the same.</summary>
    private static (uint Width, uint Height) ThumbnailSize(uint width, uint height, uint maxWidth, uint maxHeight, bool allowUpscale)
    {
        if (maxWidth == 0 || maxHeight == 0)
            throw new ArgumentException("Thumbnail dimensions must be greater than zero.");

        var ratioW = (double)maxWidth / width;
        var ratioH = (double)maxHeight / height;
        var ratio = Math.Min(ratioW, ratioH);

        // Clamp to no-upscale: "thumbnail" means a smaller (or same-size) preview, never larger.
        if (!allowUpscale)
            ratio = Math.Min(ratio, 1.0);

        return ((uint)Math.Max(1, Math.Round(width * ratio)), (uint)Math.Max(1, Math.Round(height * ratio)));
    }

    /// <summary>Crop a region from the image.</summary>
    public ImagePipeline Crop(uint x, uint y, uint width, uint height)
    {
        ThrowIfDisposed();
        if (width == 0 || height == 0)
            throw new ArgumentException("Crop dimensions must be greater than zero.");
        // Widen to ulong: `x + width` in uint arithmetic wraps silently for huge values,
        // letting an out-of-bounds region slip past the check.
        if ((ulong)x + width > Width || (ulong)y + height > Height)
            throw new ArgumentException($"Crop region ({x},{y},{width},{height}) exceeds image bounds ({Width}x{Height}).");

        Replace(PixelGeometry.Crop(_image, (int)x, (int)y, (int)width, (int)height));
        return this;
    }

    // --- Filters ---

    /// <summary>Flip the image horizontally.</summary>
    public ImagePipeline FlipHorizontal()
    {
        ThrowIfDisposed();
        PixelGeometry.FlipHorizontal(_image);
        return this;
    }

    /// <summary>Flip the image vertically.</summary>
    public ImagePipeline FlipVertical()
    {
        ThrowIfDisposed();
        PixelGeometry.FlipVertical(_image);
        return this;
    }

    /// <summary>Convert to grayscale (ITU-R BT.601 luma; alpha is kept).</summary>
    public ImagePipeline Grayscale()
    {
        ThrowIfDisposed();
        PixelAdjustments.Grayscale(_image);
        return this;
    }

    /// <summary>Adjust brightness (-255 to 255).</summary>
    public ImagePipeline Brightness(int value)
    {
        ThrowIfDisposed();
        PixelAdjustments.Brightness(_image, value);
        return this;
    }

    /// <summary>Adjust contrast (-100 to 100).</summary>
    public ImagePipeline Contrast(float value)
    {
        ThrowIfDisposed();
        PixelAdjustments.Contrast(_image, value);
        return this;
    }

    /// <summary>Scale saturation: 0 is greyscale, 1 the image as it is, above 1 more vivid (CSS <c>saturate()</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="amount"/> is negative, NaN or infinite.</exception>
    public ImagePipeline Saturate(float amount)
    {
        ThrowIfDisposed();
        ColourMatrix.Saturate(_image, amount);
        return this;
    }

    /// <summary>Rotate every hue by an angle in degrees, keeping luma (CSS <c>hue-rotate()</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="degrees"/> is NaN or infinite.</exception>
    public ImagePipeline HueRotate(float degrees)
    {
        ThrowIfDisposed();
        ColourMatrix.HueRotate(_image, degrees);
        return this;
    }

    /// <summary>Tone toward sepia: 0 is the image as it is, 1 full sepia (CSS <c>sepia()</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="amount"/> is outside 0..1.</exception>
    public ImagePipeline Sepia(float amount = 1f)
    {
        ThrowIfDisposed();
        ColourMatrix.Sepia(_image, amount);
        return this;
    }

    /// <summary>Invert the colours; alpha is kept (CSS <c>invert(1)</c>).</summary>
    public ImagePipeline Invert()
    {
        ThrowIfDisposed();
        ColourMatrix.Invert(_image);
        return this;
    }

    /// <summary>
    /// Tint toward a colour: each pixel's luma times the colour, mixed with the pixel by <paramref name="amount"/>.
    /// 1 makes a duotone from black to the colour.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="amount"/> is outside 0..1.</exception>
    public ImagePipeline Tint(byte red, byte green, byte blue, float amount = 1f)
    {
        ThrowIfDisposed();
        ColourMatrix.Tint(_image, red, green, blue, amount);
        return this;
    }

    /// <summary>Gamma correction: each value <c>v</c> (0..1) becomes <c>v^(1/gamma)</c>; above 1 brightens the mid-tones.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="gamma"/> is not a positive, finite number.</exception>
    public ImagePipeline Gamma(float gamma)
    {
        ThrowIfDisposed();
        PointAdjustments.Gamma(_image, gamma);
        return this;
    }

    /// <summary>
    /// Levels, on the 8-bit scale: the input range is stretched to the output range, through a gamma; values outside the
    /// input range clip.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the input black is not below the input white, or the gamma is not positive and finite.</exception>
    public ImagePipeline Levels(byte inputBlack, byte inputWhite, float gamma = 1f, byte outputBlack = 0, byte outputWhite = 255)
    {
        ThrowIfDisposed();
        PointAdjustments.Levels(_image, inputBlack, inputWhite, gamma, outputBlack, outputWhite);
        return this;
    }

    /// <summary>
    /// A tone curve through points (input, output, on the 8-bit scale), monotone between them; flat before the first and after
    /// the last.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown for fewer than two points, or inputs not strictly increasing.</exception>
    public ImagePipeline Curves(params ReadOnlySpan<(byte Input, byte Output)> points)
    {
        ThrowIfDisposed();
        PointAdjustments.Curves(_image, points);
        return this;
    }

    /// <summary>Black and white: a pixel whose Rec. 709 luma reaches <paramref name="level"/> becomes white, any other black.</summary>
    public ImagePipeline Threshold(byte level = 128)
    {
        ThrowIfDisposed();
        PointAdjustments.Threshold(_image, level);
        return this;
    }

    // --- Encode ---

    /// <summary>Encode the current image to the specified format.</summary>
    /// <param name="format">Target format.</param>
    /// <param name="quality">
    ///     Quality for JPEG (1-100) and WebP, written lossy (0-100, libwebp's scale). AVIF is written at the library default. Ignored for
    ///     lossless formats; lossless WebP is <see cref="EncodeWebP" /> with <see cref="WebPEncoding.Lossless" />.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">WebP with <paramref name="quality" /> above 100.</exception>
    public byte[] Encode(ImageFormat format = ImageFormat.Png, byte quality = 90)
    {
        ThrowIfDisposed();
        return ImageEncoding.Encode(_image, format, quality, Kept);
    }

    /// <summary>Encode and write to a stream.</summary>
    /// <remarks>PNG and JPEG are written straight into <paramref name="output"/>, without a copy of the encoded file.</remarks>
    public void EncodeTo(Stream output, ImageFormat format = ImageFormat.Png, byte quality = 90)
    {
        ArgumentNullException.ThrowIfNull(output);
        ThrowIfDisposed();
        ImageEncoding.Encode(_image, format, quality, output, Kept);
    }

    /// <summary>Encode the current image as WebP, lossless or lossy.</summary>
    /// <param name="encoding">Lossless, or lossy, as <see cref="Encode" /> with <see cref="ImageFormat.WebP" /> writes.</param>
    /// <param name="quality">For lossy, 0 to 100 on libwebp's scale, where 75 is its default. Ignored for lossless.</param>
    /// <param name="level">
    /// For lossless, <see cref="CompressionLevel.SmallestSize" /> writes a smaller file, about as small as libwebp's at its default
    /// effort and in less time than it takes, but some twenty times slower than every other level. Ignored for lossy.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="quality" /> is above 100, or <paramref name="encoding" /> is not one of the values.</exception>
    public byte[] EncodeWebP(WebPEncoding encoding, byte quality = 75, CompressionLevel level = CompressionLevel.Optimal)
    {
        ThrowIfDisposed();
        return ImageEncoding.EncodeWebP(_image, encoding, quality, level, Kept);
    }

    /// <summary>Encode the current image as WebP, lossless or lossy, and write it to a stream.</summary>
    /// <param name="output">Where the file is written.</param>
    /// <param name="encoding">Lossless, or lossy, as <see cref="EncodeTo" /> with <see cref="ImageFormat.WebP" /> writes.</param>
    /// <param name="quality">For lossy, 0 to 100 on libwebp's scale, where 75 is its default. Ignored for lossless.</param>
    /// <param name="level">
    /// For lossless, <see cref="CompressionLevel.SmallestSize" /> writes a smaller file, about as small as libwebp's at its default
    /// effort and in less time than it takes, but some twenty times slower than every other level. Ignored for lossy.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="quality" /> is above 100, or <paramref name="encoding" /> is not one of the values.</exception>
    public void EncodeWebPTo(Stream output, WebPEncoding encoding, byte quality = 75, CompressionLevel level = CompressionLevel.Optimal)
    {
        ArgumentNullException.ThrowIfNull(output);
        ThrowIfDisposed();
        ImageEncoding.EncodeWebP(_image, encoding, quality, level, output, Kept);
    }

    /// <summary>
    /// Encode the current image as an indexed PNG of at most 256 colours (PNG8). An image of at most 256 colours, alpha
    /// counted, loses nothing; more are quantized to 256, and there a translucent pixel is drawn opaque.
    /// </summary>
    /// <param name="dither">Whether to diffuse the quantization error (Floyd-Steinberg), which hides banding in gradients at some cost in size.</param>
    public byte[] EncodePng8(bool dither = false)
    {
        ThrowIfDisposed();
        using var output = new MemoryStream();
        ImageEncoding.EncodePng8(_image, dither, output, Kept);
        return output.ToArray();
    }

    /// <summary>Encode the current image as an indexed PNG (see <see cref="EncodePng8" />) and write it to a stream.</summary>
    public void EncodePng8To(Stream output, bool dither = false)
    {
        ArgumentNullException.ThrowIfNull(output);
        ThrowIfDisposed();
        ImageEncoding.EncodePng8(_image, dither, output, Kept);
    }

    /// <summary>Encode asynchronously.</summary>
    public Task<byte[]> EncodeAsync(ImageFormat format = ImageFormat.Png, byte quality = 90, CancellationToken ct = default)
        => Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            return Encode(format, quality);
        }, ct);

    /// <summary>Encode and write to a stream asynchronously.</summary>
    public async Task EncodeToStreamAsync(Stream output, ImageFormat format = ImageFormat.Png, byte quality = 90, CancellationToken ct = default)
    {
        var bytes = await EncodeAsync(format, quality, ct).ConfigureAwait(false);
        await output.WriteAsync(bytes, ct).ConfigureAwait(false);
    }

    // --- Internal ---

    private static int Dimension(uint value)
        => value <= int.MaxValue ? (int)value : throw new ArgumentOutOfRangeException(nameof(value), value, "A dimension above int.MaxValue cannot be allocated.");

    private void Replace(PixelBuffer image)
    {
        if (ReferenceEquals(image, _image))
            return;
        _image.Dispose();
        _image = image;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _image.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}
