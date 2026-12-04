// Follows libwebp (BSD-3-Clause, Copyright (c) 2010 Google Inc.): see THIRD-PARTY-NOTICES.md.
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Pragmatic.Imaging.Codecs.Animations;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.WebP;

/// <summary>
///     Decodes WebP to RGBA: lossless (VP8L), lossy (VP8) with or without an alpha plane, in the simple or
///     the extended container. An animation decodes to its first frame on a transparent canvas, the
///     picture libwebp's animation decoder gives for frame 0. Metadata chunks are not read.
/// </summary>
public static class WebPDecoder
{
    /// <summary>Whether the bytes start like a WebP file: <c>RIFF</c>, a size, <c>WEBP</c>.</summary>
    public static bool IsWebP(ReadOnlySpan<byte> encoded) => WebPContainer.HasSignature(encoded);

    /// <summary>The size of the image as shown. The bytes may be the start of the file: the first 30 are enough.</summary>
    /// <exception cref="ImageDecodeException">The bytes are not a WebP header.</exception>
    public static (int Width, int Height) Identify(ReadOnlySpan<byte> encoded) => WebPContainer.Identify(encoded);

    /// <summary>Decodes the image, or an animation's first frame.</summary>
    /// <exception cref="ImageDecodeException">The bytes are truncated, corrupt, or not WebP.</exception>
    public static PixelBuffer Decode(ReadOnlySpan<byte> encoded)
    {
        var layout = WebPContainer.Read(encoded);
        var image = encoded.Slice(layout.Image.Offset, layout.Image.Length);
        var result = new PixelBuffer(layout.CanvasWidth, layout.CanvasHeight);
        try
        {
            if (!layout.IsAnimated)
            {
                DecodeFrame(image, encoded, layout, result.Pixels);
                return result;
            }

            // Frame 0 is a key frame: the canvas starts transparent and the frame is written over it as
            // decoded, not blended (libwebp's anim_decode.c).
            result.Pixels.Clear();
            var (width, height) = FrameSize(layout, image);
            var length = width * height * 4;
            var frame = ArrayPool<byte>.Shared.Rent(length);
            try
            {
                DecodeFrame(image, encoded, layout, frame.AsSpan(0, length));
                for (var y = 0; y < height; y++)
                    frame.AsSpan(y * width * 4, width * 4).CopyTo(result.Row(layout.FrameY + y)[(layout.FrameX * 4)..]);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(frame);
            }

            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    /// <summary>How many frames the file holds, from its chunks and frame headers alone; a still image is one.</summary>
    /// <exception cref="ImageDecodeException">The bytes are truncated, corrupt, or not WebP.</exception>
    public static int FrameCount(ReadOnlySpan<byte> encoded) => WebPContainer.Frames(encoded, out _).Count;

    /// <summary>
    ///     Every frame, each the canvas as libwebp's animation decoder shows it: the canvas starts transparent, a frame
    ///     that blends is alpha-blended over it as straight (not premultiplied) RGBA, one that does not replaces its
    ///     rectangle, and a frame disposed to the background has its rectangle cleared to transparent afterwards, whatever
    ///     background colour the file names. A still image is one frame, played once.
    /// </summary>
    /// <remarks>Each frame is a whole canvas: a caller holding untrusted files checks <see cref="FrameCount" /> first.</remarks>
    /// <exception cref="ImageDecodeException">The bytes are truncated, corrupt, or not WebP.</exception>
    public static Animation DecodeAnimation(ReadOnlySpan<byte> encoded)
    {
        var frames = WebPContainer.Frames(encoded, out var playCount);
        var first = frames[0].Layout;
        var canvas = new PixelBuffer(first.CanvasWidth, first.CanvasHeight);
        var shown = new List<AnimationFrame>(frames.Count);
        byte[] pixels = [];
        try
        {
            canvas.Pixels.Clear();
            // The rectangle the previous frame cleared, empty when it cleared none; before the first frame, the whole
            // canvas, so that the first frame is copied and not blended, as libwebp takes it as a key frame.
            var cleared = new PixelRectangle(0, 0, canvas.Width, canvas.Height);
            foreach (var frame in frames)
            {
                var length = frame.Width * frame.Height * 4;
                if (pixels.Length < length)
                {
                    ArrayPool<byte>.Shared.Return(pixels);
                    pixels = ArrayPool<byte>.Shared.Rent(length);
                }

                var layout = frame.Layout;
                DecodeFrame(encoded.Slice(layout.Image.Offset, layout.Image.Length), encoded, layout, pixels.AsSpan(0, length));
                for (var y = 0; y < frame.Height; y++)
                {
                    var source = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan(y * frame.Width * 4, frame.Width * 4));
                    var target = MemoryMarshal.Cast<byte, uint>(canvas.Row(layout.FrameY + y).Slice(layout.FrameX * 4, frame.Width * 4));
                    if (!frame.Blend)
                    {
                        source.CopyTo(target);
                        continue;
                    }

                    // libwebp's animation decoder blends only outside the rectangle the previous frame cleared; inside
                    // it the frame's pixels are taken as they are.
                    var canvasY = layout.FrameY + y;
                    var left = 0;
                    var right = 0;
                    if (canvasY >= cleared.Top && canvasY < cleared.Bottom)
                    {
                        left = Math.Clamp(cleared.Left - layout.FrameX, 0, frame.Width);
                        right = Math.Clamp(cleared.Right - layout.FrameX, left, frame.Width);
                    }

                    WebPBlend.Over(source[..left], target[..left]);
                    source[left..right].CopyTo(target[left..right]);
                    WebPBlend.Over(source[right..], target[right..]);
                }

                var image = new PixelBuffer(canvas.Width, canvas.Height);
                canvas.Pixels.CopyTo(image.Pixels);
                shown.Add(new AnimationFrame(image, TimeSpan.FromMilliseconds(frame.Duration),
                    frame.DisposeToBackground ? FrameDisposal.Background : FrameDisposal.None));

                cleared = new PixelRectangle(0, 0, 0, 0);
                if (frame.DisposeToBackground)
                {
                    for (var y = 0; y < frame.Height; y++)
                        canvas.Row(layout.FrameY + y).Slice(layout.FrameX * 4, frame.Width * 4).Clear();
                    cleared = new PixelRectangle(layout.FrameX, layout.FrameY, layout.FrameX + frame.Width, layout.FrameY + frame.Height);
                }
            }

            return new Animation(shown, playCount);
        }
        catch
        {
            foreach (var frame in shown)
                frame.Dispose();
            throw;
        }
        finally
        {
            canvas.Dispose();
            ArrayPool<byte>.Shared.Return(pixels);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void DecodeFrame(ReadOnlySpan<byte> image, ReadOnlySpan<byte> file, WebPLayout layout, Span<byte> rgba)
    {
        if (layout.IsLossless)
        {
            // ARGB as a little-endian word is the bytes B, G, R, A: decoded in place, then R and B swapped.
            Vp8LDecoder.Decode(image, MemoryMarshal.Cast<byte, uint>(rgba));
            SwapRedAndBlue(rgba);
            return;
        }

        var workspace = Vp8DecoderWorkspace.Take();
        var frame = Vp8Decoder.Decode(image, workspace);
        try
        {
            Vp8YuvConverter.ToRgba(frame, rgba);

            // An ALPH chunk counts only when the extended header says the image has alpha: libwebp's reading
            // (through Skia) and the native library's both leave the image opaque otherwise.
            if (layout.HasAlpha && layout.Alpha.Length > 0)
                WebPAlpha.Apply(file.Slice(layout.Alpha.Offset, layout.Alpha.Length), frame.Width, frame.Height, rgba);
        }
        catch
        {
            frame.Dispose();
            throw;
        }

        Vp8DecoderWorkspace.Give(workspace);
    }

    private static void SwapRedAndBlue(Span<byte> pixels)
    {
        var i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var order = Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);
            for (; i + 16 <= pixels.Length; i += 16)
            {
                var block = Vector128.Create<byte>(pixels[i..]);
                Vector128.Shuffle(block, order).CopyTo(pixels[i..]);
            }
        }

        for (; i < pixels.Length; i += 4)
            (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
    }

    private static (int Width, int Height) FrameSize(WebPLayout layout, ReadOnlySpan<byte> image)
    {
        if (!layout.IsLossless)
            return Vp8Decoder.ReadHeader(image);
        var (width, height, _) = Vp8LDecoder.ReadHeader(image);
        return (width, height);
    }
}
