using System.Buffers;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Animations;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Imaging.Engine;

namespace Pragmatic.Imaging;

/// <summary>
///     The frames of an animated image, each the whole canvas as it is shown, with its delay, and the loop count the file
///     asks for. Reads and writes GIF; a file of one frame is an animation of one frame.
/// </summary>
/// <remarks>
///     A frame is held composed, so it can be resized, drawn on or encoded alone like any image. The frames of a GIF
///     disposed to the background are cleared to transparent, as browsers clear them, whatever background colour the file
///     names.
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
        return Load((ReadOnlySpan<byte>)data, options);
    }

    /// <inheritdoc cref="Load(byte[], ImagingOptions?)" />
    public static ImageAnimation Load(ReadOnlySpan<byte> data, ImagingOptions? options = null)
    {
        options ??= ImagingOptions.Default;
        options.ValidateInput(data.Length);

        var info = ImageDecoding.Identify(data);
        options.ValidateDecoded(info.Width, info.Height);
        options.ValidateFormat(info.Format);
        if (info.Format != ImageFormat.Gif)
            throw new ImagingException($"Animation frames are read from GIF; this is {info.Format}.", ImagingError.UnsupportedFormat);

        try
        {
            var frames = GifDecoder.FrameCount(data);
            var pixels = (long)info.Width * info.Height * frames;
            if (pixels > (long)options.MaxMegapixels * 1_000_000)
                throw new ImagingException(
                    $"The animation's {frames} frames of {info.Width}x{info.Height} ({pixels / 1_000_000.0:F1} MP) exceed the limit ({options.MaxMegapixels} MP).",
                    ImagingError.MaxMegapixelsExceeded);
            return new ImageAnimation(GifDecoder.DecodeAnimation(data));
        }
        catch (ImageDecodeException e)
        {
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
            return Load(buffer.AsSpan(0, length), options);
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

    /// <summary>The loop count as the file stores it: 0 loops forever, and null, a file with none, plays once.</summary>
    public int? LoopCount { get { ThrowIfDisposed(); return _animation.LoopCount; } }

    /// <summary>Resize every frame to the specified dimensions; the frame count, delays and loop count stay.</summary>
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
        _animation = new Animation(resized, previous.LoopCount);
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

    /// <summary>Encode every frame, with its delay, and the loop count.</summary>
    /// <param name="format">GIF; any other format is refused.</param>
    /// <exception cref="ImagingException">
    ///     The format is not GIF (<see cref="ImagingError.UnsupportedFormat" />), or the animation is too large for it
    ///     (<see cref="ImagingError.EncodeFailed" />).
    /// </exception>
    public byte[] Encode(ImageFormat format = ImageFormat.Gif)
    {
        ThrowIfDisposed();
        if (format != ImageFormat.Gif)
            throw new ImagingException($"Animations are written as GIF; {format} is not.", ImagingError.UnsupportedFormat);
        try
        {
            return GifEncoder.EncodeAnimation(_animation);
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
