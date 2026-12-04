using System.Buffers;
using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs.Animations;

namespace Pragmatic.Imaging.Codecs.Gif;

/// <summary>
///     Decodes a GIF's first frame to RGBA on its logical screen, the picture the native library returned (the
///     image crate 0.25 over the gif crate 0.14): the frame at its offset, clipped to the screen, transparent
///     black around it; its transparent index as that colour with alpha 0; an index past the colour table
///     transparent black. Interlaced frames are put back in row order. <see cref="DecodeAnimation" /> reads every frame.
/// </summary>
public static class GifDecoder
{
    /// <summary>Whether the bytes start like a GIF file.</summary>
    public static bool IsGif(ReadOnlySpan<byte> encoded) => GifHeader.HasSignature(encoded);

    /// <summary>The size of the image, its logical screen, from the first 13 bytes.</summary>
    /// <exception cref="ImageDecodeException">The bytes are not a GIF header.</exception>
    public static (int Width, int Height) Identify(ReadOnlySpan<byte> encoded) => GifHeader.Identify(encoded);

    /// <exception cref="ImageDecodeException">The bytes are truncated, corrupt, or not a GIF this decoder reads.</exception>
    public static PixelBuffer Decode(ReadOnlySpan<byte> encoded)
    {
        var header = GifHeader.Read(encoded);
        if (header.Width == 0 || header.Height == 0)
            throw new ImageDecodeException("GIF: the logical screen has no pixels.");

        // A frame with no pixels reads no data; the gif crate refuses it unless it is interlaced and has no rows.
        var pixels = header.FrameWidth * header.FrameHeight;
        if (pixels == 0 && !(header.Interlaced && header.FrameHeight == 0))
            throw new ImageDecodeException("GIF: the frame has no pixels.");

        var image = new PixelBuffer(header.Width, header.Height);
        var indices = ArrayPool<byte>.Shared.Rent(Math.Max(pixels, 1));
        var table = ArrayPool<byte>.Shared.Rent(GifLzwDecoder.TableBytes);
        try
        {
            image.Pixels.Clear();
            if (pixels > 0)
            {
                var decoder = new GifLzwDecoder(new GifSubBlocks(encoded, header.DataStart), header.MinimumCodeSize, table);
                decoder.Decode(indices.AsSpan(0, pixels));
                Compose(header, encoded.Slice(header.PaletteStart, header.PaletteLength), indices, image, overTransparent: true);
            }

            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(indices);
            ArrayPool<byte>.Shared.Return(table);
        }
    }

    /// <summary>How many frames the file holds, from its blocks alone: no frame is decoded and nothing is allocated for one.</summary>
    /// <exception cref="ImageDecodeException">The bytes are truncated, corrupt, or not a GIF this decoder reads.</exception>
    public static int FrameCount(ReadOnlySpan<byte> encoded)
    {
        var screen = GifScreen.Read(encoded);
        var position = screen.FramesStart;
        int? loop = null;
        var count = 0;
        // A file that ends after a frame's data, with no trailer, ends there.
        while (position < encoded.Length && GifHeader.Next(encoded, ref position, screen, ref loop) is { } header)
        {
            count++;
            position = AfterData(encoded, header.DataStart);
        }

        return count > 0 ? count : throw new ImageDecodeException("GIF: the file has no image.");
    }

    /// <summary>
    ///     Every frame, each composed on the logical screen as browsers compose it: the canvas starts transparent, a
    ///     frame's transparent index leaves what is under it, and after the frame its area is kept, cleared to transparent
    ///     (disposal 2, whatever the background colour) or put back as it was before the frame (disposal 3). A disposal of
    ///     4 to 7, which GIF leaves undefined, keeps the frame. The delay is the graphic control extension's, 0 when the
    ///     frame has none. The play count is the NETSCAPE2.0 (or ANIMEXTS1.0) extension's repeats, plus the first play.
    /// </summary>
    /// <remarks>Each frame is a whole canvas: a caller holding untrusted files checks <see cref="FrameCount" /> first.</remarks>
    /// <exception cref="ImageDecodeException">The bytes are truncated, corrupt, or not a GIF this decoder reads.</exception>
    public static Animation DecodeAnimation(ReadOnlySpan<byte> encoded)
    {
        var screen = GifScreen.Read(encoded);
        if (screen.Width == 0 || screen.Height == 0)
            throw new ImageDecodeException("GIF: the logical screen has no pixels.");

        var frames = new List<AnimationFrame>();
        var canvas = new PixelBuffer(screen.Width, screen.Height);
        PixelBuffer? saved = null;
        var table = ArrayPool<byte>.Shared.Rent(GifLzwDecoder.TableBytes);
        var indices = ArrayPool<byte>.Shared.Rent(1);
        try
        {
            canvas.Pixels.Clear();
            var position = screen.FramesStart;
            int? loop = null;
            while (position < encoded.Length && GifHeader.Next(encoded, ref position, screen, ref loop) is { } header)
            {
                var pixels = header.FrameWidth * header.FrameHeight;
                if (pixels == 0 && !(header.Interlaced && header.FrameHeight == 0))
                    throw new ImageDecodeException("GIF: a frame has no pixels.");
                if (header.Disposal == 3)
                {
                    saved ??= new PixelBuffer(screen.Width, screen.Height);
                    canvas.Pixels.CopyTo(saved.Pixels);
                }

                if (pixels > 0)
                {
                    if (indices.Length < pixels)
                    {
                        ArrayPool<byte>.Shared.Return(indices);
                        indices = ArrayPool<byte>.Shared.Rent(pixels);
                    }

                    new GifLzwDecoder(new GifSubBlocks(encoded, header.DataStart), header.MinimumCodeSize, table).Decode(indices.AsSpan(0, pixels));
                    Compose(header, encoded.Slice(header.PaletteStart, header.PaletteLength), indices, canvas, overTransparent: false);
                }

                var shown = new PixelBuffer(screen.Width, screen.Height);
                canvas.Pixels.CopyTo(shown.Pixels);
                frames.Add(new AnimationFrame(shown, TimeSpan.FromMilliseconds(header.Delay * 10L), Disposal(header.Disposal)));

                if (header.Disposal == 2)
                    Clear(canvas, header);
                else if (header.Disposal == 3)
                    saved!.Pixels.CopyTo(canvas.Pixels);
                position = AfterData(encoded, header.DataStart);
            }

            // NETSCAPE2.0 counts the repeats after the first play, 0 for forever; a file without it plays once.
            var plays = loop switch { null => 1, 0 => Animation.Forever, var repeats => repeats.Value + 1 };
            return frames.Count > 0 ? new Animation(frames, plays) : throw new ImageDecodeException("GIF: the file has no image.");
        }
        catch
        {
            foreach (var frame in frames)
                frame.Dispose();
            throw;
        }
        finally
        {
            canvas.Dispose();
            saved?.Dispose();
            ArrayPool<byte>.Shared.Return(indices);
            ArrayPool<byte>.Shared.Return(table);
        }
    }

    private static FrameDisposal Disposal(int method) => method switch
    {
        2 => FrameDisposal.Background,
        3 => FrameDisposal.Previous,
        _ => FrameDisposal.None,
    };

    // The frame's area on the screen, cleared to transparent black.
    private static void Clear(PixelBuffer canvas, in GifHeader header)
    {
        var right = Math.Min(header.FrameLeft + header.FrameWidth, canvas.Width);
        var bottom = Math.Min(header.FrameTop + header.FrameHeight, canvas.Height);
        if (right <= header.FrameLeft)
            return;
        for (var y = header.FrameTop; y < bottom; y++)
            canvas.Row(y).Slice(header.FrameLeft * 4, (right - header.FrameLeft) * 4).Clear();
    }

    // Where the blocks after a frame start: past its data sub-blocks and their terminator.
    private static int AfterData(ReadOnlySpan<byte> data, int position)
    {
        while (true)
        {
            if (position >= data.Length)
                throw new ImageDecodeException("GIF: a frame's data is truncated.");
            int length = data[position++];
            if (length == 0)
                return position;
            position += length;
        }
    }

    // The frame's pixels onto the screen. Over transparent, a transparent index writes its colour with alpha 0, as the
    // native library's first frame did; otherwise it leaves the pixel under it, as a frame over the ones before does.
    private static void Compose(in GifHeader header, ReadOnlySpan<byte> palette, byte[] indices, PixelBuffer image, bool overTransparent)
    {
        var width = header.FrameWidth;
        var height = header.FrameHeight;
        var right = Math.Min(header.FrameLeft + width, header.Width);
        var columns = right - header.FrameLeft;

        // Each index's pixel, once: the entry's colour, alpha 0 at the transparent index, and transparent black past
        // the table.
        Span<uint> colours = stackalloc uint[256];
        colours.Clear();
        for (var index = 0; index < 256 && index * 3 + 3 <= palette.Length; index++)
        {
            var alpha = index == header.Transparent ? 0u : 0xFFu;
            colours[index] = palette[index * 3] | ((uint)palette[index * 3 + 1] << 8) | ((uint)palette[index * 3 + 2] << 16) | (alpha << 24);
        }

        // Interlaced rows come every 8th from 0, every 8th from 4, every 4th from 2, then every 2nd from 1.
        var row = 0;
        var pass = 0;
        for (var stored = 0; stored < height; stored++)
        {
            var y = header.FrameTop + row;
            if (columns > 0 && y < header.Height)
            {
                var source = indices.AsSpan(stored * width, columns);
                var target = MemoryMarshal.Cast<byte, uint>(image.Row(y).Slice(header.FrameLeft * 4, columns * 4));
                if (overTransparent)
                {
                    for (var x = 0; x < target.Length; x++)
                        target[x] = colours[source[x]];
                }
                else
                {
                    for (var x = 0; x < target.Length; x++)
                    {
                        var colour = colours[source[x]];
                        if (colour >> 24 != 0)
                            target[x] = colour;
                    }
                }
            }

            if (!header.Interlaced)
            {
                row++;
                continue;
            }

            row += pass switch { 0 or 1 => 8, 2 => 4, _ => 2 };
            while (row >= height && pass < 3)
            {
                pass++;
                row = pass switch { 1 => 4, 2 => 2, _ => 1 };
            }
        }
    }
}
