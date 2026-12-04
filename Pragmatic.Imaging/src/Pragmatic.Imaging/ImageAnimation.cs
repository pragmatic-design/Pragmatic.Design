using System.Buffers;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Animations;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Imaging.Codecs.WebP;
using Pragmatic.Imaging.Engine;

namespace Pragmatic.Imaging;

/// <summary>
///     The frames of an animated image, each the whole canvas as it is shown, with its delay, and how many times the file
///     asks to be played. Reads and writes GIF, animated WebP and APNG; a file of one frame, a PNG that is not animated
///     included, is an animation of one frame played once.
/// </summary>
/// <remarks>
///     A frame is held composed, so it can be resized, drawn on or encoded alone like any image. The frames of a GIF
///     disposed to the background are cleared to transparent, as browsers clear them, whatever background colour the file
///     names; an APNG's default image that is not its first frame is not a frame.
/// </remarks>
public sealed class ImageAnimation : IDisposable
{
    private Animation _animation;
    private bool _disposed;

    private ImageAnimation(Animation animation) => _animation = animation;

    /// <summary>Load an animation from a byte array.</summary>
    /// <param name="data">Encoded image bytes.</param>
    /// <param name="options">
    ///     Safety limits. Defaults to <see cref="ImagingOptions.Default" />. <see cref="ImagingOptions.MaxMegapixels" /> bounds
    ///     every frame together, since each is held as a whole canvas: the frames are counted before any is decoded.
    /// </param>
    /// <exception cref="ImagingException">
    ///     A limit is exceeded, the bytes do not decode, or the format is not one this reads frames from
    ///     (<see cref="ImagingError.UnsupportedFormat" />).
    /// </exception>
    public static ImageAnimation Load(byte[] data, ImagingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Load(data, data, options);
    }

    /// <inheritdoc cref="Load(byte[], ImagingOptions?)" />
    /// <remarks>A PNG is copied into an array of its own before it is decoded, as its decoder reads from memory.</remarks>
    public static ImageAnimation Load(ReadOnlySpan<byte> data, ImagingOptions? options = null) => Load(data, null, options);

    // The PNG decoder inflates from memory: given the same bytes as memory, it reads them in place.
    private static ImageAnimation Load(ReadOnlySpan<byte> data, ReadOnlyMemory<byte>? memory, ImagingOptions? options)
    {
        options ??= ImagingOptions.Default;
        options.ValidateInput(data.Length);

        var info = ImageDecoding.Identify(data);
        options.ValidateDecoded(info.Width, info.Height);
        options.ValidateFormat(info.Format);
        if (info.Format is not (ImageFormat.Gif or ImageFormat.WebP or ImageFormat.Png))
            throw new ImagingException($"Animation frames are read from GIF, WebP and PNG; this is {info.Format}.", ImagingError.UnsupportedFormat);

        try
        {
            var frames = info.Format switch
            {
                ImageFormat.Gif => GifDecoder.FrameCount(data),
                ImageFormat.WebP => WebPDecoder.FrameCount(data),
                _ => PngDecoder.FrameCount(data),
            };
            var pixels = (long)info.Width * info.Height * frames;
            if (pixels > (long)options.MaxMegapixels * 1_000_000)
                throw new ImagingException(
                    $"The animation's {frames} frames of {info.Width}x{info.Height} ({pixels / 1_000_000.0:F1} MP) exceed the limit ({options.MaxMegapixels} MP).",
                    ImagingError.MaxMegapixelsExceeded);
            return new ImageAnimation(info.Format switch
            {
                ImageFormat.Gif => GifDecoder.DecodeAnimation(data),
                ImageFormat.WebP => WebPDecoder.DecodeAnimation(data),
                _ => PngDecoder.DecodeAnimation(memory ?? data.ToArray()),
            });
        }
        catch (ImageDecodeException e)
        {
            throw ImageDecoding.Failed(e);
        }
        catch (InvalidDataException e)
        {
            // The PNG decoder inflates through ZLibStream, which reports corrupt deflate data this way.
            throw ImageDecoding.Failed(e);
        }
    }

    /// <inheritdoc cref="Load(byte[], ImagingOptions?)" />
    /// <remarks>The encoded bytes are read into a buffer rented from <see cref="ArrayPool{T}.Shared" />, as <see cref="ImagePipeline" /> reads them.</remarks>
    public static ImageAnimation Load(Stream stream, ImagingOptions? options = null)
    {
        options ??= ImagingOptions.Default;
        var buffer = RentedStreamReader.Read(stream, options.MaxInputBytes, overLimitThrows: true, out var length);
        try
        {
            return Load(buffer.AsSpan(0, length), buffer.AsMemory(0, length), options);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>The canvas width, every frame's.</summary>
    public uint Width { get { ThrowIfDisposed(); return (uint)_animation.Width; } }

    /// <summary>The canvas height, every frame's.</summary>
    public uint Height { get { ThrowIfDisposed(); return (uint)_animation.Height; } }

    public int FrameCount { get { ThrowIfDisposed(); return _animation.Frames.Count; } }

    /// <summary>How long each frame is shown, in order.</summary>
    public IReadOnlyList<TimeSpan> Delays { get { ThrowIfDisposed(); return [.. _animation.Frames.Select(f => f.Delay)]; } }

    /// <summary>
    ///     How many times the animation is played, 0 for forever: a GIF's loop count is the repeats after the first play, so
    ///     a GIF that stores 2 plays 3 times, and one that stores none plays once; WebP and APNG store the plays.
    /// </summary>
    public int PlayCount { get { ThrowIfDisposed(); return _animation.PlayCount; } }

    /// <summary>Resize every frame to the specified dimensions; the frame count, delays and play count stay.</summary>
    public ImageAnimation Resize(uint width, uint height, ResizeFilter filter = ResizeFilter.Lanczos3)
    {
        ThrowIfDisposed();
        if (width == 0 || height == 0)
            throw new ArgumentException("Resize dimensions must be greater than zero.");
        if (!Enum.IsDefined(filter))
            throw new ArgumentOutOfRangeException(nameof(filter), filter, "Not a resize filter.");
        if (width > int.MaxValue || height > int.MaxValue)
            throw new ArgumentOutOfRangeException(width > int.MaxValue ? nameof(width) : nameof(height), "A dimension above int.MaxValue cannot be allocated.");

        var resized = new List<AnimationFrame>(_animation.Frames.Count);
        try
        {
            foreach (var frame in _animation.Frames)
            {
                var image = Resampler.Resize(frame.Image, (int)width, (int)height, (Codecs.Transforms.ResizeFilter)(int)filter);
                // A resampler that has nothing to do hands back the same buffer; each frame owns its own.
                if (ReferenceEquals(image, frame.Image))
                {
                    image = new PixelBuffer(frame.Image.Width, frame.Image.Height, frame.Image.Format);
                    frame.Image.Pixels.CopyTo(image.Pixels);
                }

                resized.Add(new AnimationFrame(image, frame.Delay, frame.Disposal));
            }
        }
        catch
        {
            foreach (var frame in resized)
                frame.Dispose();
            throw;
        }

        var previous = _animation;
        _animation = new Animation(resized, previous.PlayCount);
        previous.Dispose();
        return this;
    }

    /// <summary>A copy of one frame, the canvas as it is shown, as a pipeline of its own.</summary>
    public ImagePipeline Frame(int index)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _animation.Frames.Count);
        var source = _animation.Frames[index].Image;
        var copy = new PixelBuffer(source.Width, source.Height, source.Format);
        source.Pixels.CopyTo(copy.Pixels);
        return ImagePipeline.Of(copy);
    }

    /// <summary>Encode every frame, with its delay, and the play count.</summary>
    /// <param name="format">
    ///     GIF, each frame quantized to a palette of its own; WebP, each frame lossless; or PNG, an APNG, each frame
    ///     exact. Any other format is refused.
    /// </param>
    /// <exception cref="ImagingException">
    ///     The format is none of the three (<see cref="ImagingError.UnsupportedFormat" />), or the animation is too large
    ///     for it, or played more times than it can store (<see cref="ImagingError.EncodeFailed" />).
    /// </exception>
    public byte[] Encode(ImageFormat format = ImageFormat.Gif)
    {
        ThrowIfDisposed();
        if (format is not (ImageFormat.Gif or ImageFormat.WebP or ImageFormat.Png))
            throw new ImagingException($"Animations are written as GIF, WebP or PNG; {format} is not.", ImagingError.UnsupportedFormat);
        try
        {
            return format switch
            {
                ImageFormat.Gif => GifEncoder.EncodeAnimation(_animation),
                ImageFormat.WebP => WebPEncoder.EncodeAnimation(_animation),
                _ => PngEncoder.EncodeAnimation(_animation),
            };
        }
        catch (ArgumentException e)
        {
            throw new ImagingException(e.Message, e, ImagingError.EncodeFailed);
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _animation.Dispose();
    }
}
