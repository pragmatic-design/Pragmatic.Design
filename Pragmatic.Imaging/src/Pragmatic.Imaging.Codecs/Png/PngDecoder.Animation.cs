using System.Buffers.Binary;
using System.IO.Compression;
using Pragmatic.Imaging.Codecs.Animations;

namespace Pragmatic.Imaging.Codecs.Png;

public static partial class PngDecoder
{
    /// <summary>
    ///     How many frames the animation holds, from its chunks alone: each <c>fcTL</c>; a PNG that is not an animation is
    ///     one frame.
    /// </summary>
    /// <exception cref="ImageDecodeException">The bytes are truncated, corrupt, or not PNG.</exception>
    public static int FrameCount(ReadOnlySpan<byte> encoded) => ReadAnimation(encoded).Frames.Count;

    /// <summary>
    ///     Every frame of an APNG, each the canvas as it is shown: the canvas starts transparent, a frame that blends
    ///     <c>OVER</c> is composed over it with the PNG specification's straight-alpha "over", rounded to the nearest
    ///     value, and one that blends <c>SOURCE</c> replaces its rectangle; afterwards its rectangle is kept, cleared to
    ///     transparent, or put back as it was (a first frame that asks for this is cleared instead, as the format says).
    ///     The default image, an <c>IDAT</c> no <c>fcTL</c> precedes, is not a frame. A frame of more than 8 bits a
    ///     sample is reduced to 8, as every frame is held as 8-bit RGBA. A PNG that is not an animation is one frame,
    ///     played once.
    /// </summary>
    /// <remarks>Each frame is a whole canvas: a caller holding untrusted files checks <see cref="FrameCount" /> first.</remarks>
    /// <exception cref="ImageDecodeException">The bytes are truncated, corrupt, or not PNG.</exception>
    public static Animation DecodeAnimation(ReadOnlyMemory<byte> encoded)
    {
        var (header, palette, frames, playCount) = ReadAnimation(encoded.Span);
        if (header.ColorType == PngColorType.Palette && palette.Count == 0)
            throw new ImageDecodeException("PNG is palette-based and has no PLTE chunk.");

        var canvas = new PixelBuffer(header.Width, header.Height);
        PixelBuffer? saved = null;
        var shown = new List<AnimationFrame>(frames.Count);
        try
        {
            canvas.Pixels.Clear();
            for (var n = 0; n < frames.Count; n++)
            {
                var (control, data) = frames[n];
                if (data.Count == 0)
                    throw new ImageDecodeException("APNG: a frame has no image data.");
                var dispose = n == 0 && control.Dispose == ApngFrameControl.DisposePrevious ? ApngFrameControl.DisposeBackground : control.Dispose;
                if (dispose == ApngFrameControl.DisposePrevious)
                {
                    saved ??= new PixelBuffer(header.Width, header.Height);
                    canvas.Pixels.CopyTo(saved.Pixels);
                }

                var frameHeader = header with { Width = control.Width, Height = control.Height };
                using (var decoded = new PixelBuffer(control.Width, control.Height, PngWideScanlineConverter.FormatOf(frameHeader, palette)))
                {
                    using (var inflater = new ZLibStream(new PngIdatStream(encoded, data), CompressionMode.Decompress))
                    {
                        if (frameHeader.Interlaced)
                            DecodeInterlaced(inflater, frameHeader, palette, decoded);
                        else
                            DecodeRows(inflater, frameHeader, palette, decoded);
                    }

                    using var rgba = new Rgba8Lease(decoded);
                    Draw(rgba.Image, canvas, control);
                }

                var image = new PixelBuffer(header.Width, header.Height);
                canvas.Pixels.CopyTo(image.Pixels);
                shown.Add(new AnimationFrame(image, control.Delay, dispose switch
                {
                    ApngFrameControl.DisposeBackground => FrameDisposal.Background,
                    ApngFrameControl.DisposePrevious => FrameDisposal.Previous,
                    _ => FrameDisposal.None,
                }));

                if (dispose == ApngFrameControl.DisposeBackground)
                {
                    for (var y = control.Top; y < control.Top + control.Height; y++)
                        canvas.Row(y).Slice(control.Left * 4, control.Width * 4).Clear();
                }
                else if (dispose == ApngFrameControl.DisposePrevious)
                {
                    saved!.Pixels.CopyTo(canvas.Pixels);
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
            saved?.Dispose();
        }
    }

    // The frame onto its rectangle of the canvas: replacing it, or over it.
    private static void Draw(PixelBuffer frame, PixelBuffer canvas, in ApngFrameControl control)
    {
        for (var y = 0; y < control.Height; y++)
        {
            var source = frame.Row(y);
            var target = canvas.Row(control.Top + y).Slice(control.Left * 4, control.Width * 4);
            if (control.Blend == ApngFrameControl.BlendSource)
            {
                source.CopyTo(target);
                continue;
            }

            for (var x = 0; x < target.Length; x += 4)
                ApngBlend.Over(source.Slice(x, 4), target.Slice(x, 4));
        }
    }

    /// <summary>
    ///     The chunks an animation needs: the header and palette, each frame's control and data, and the play count. A PNG
    ///     with no <c>acTL</c> is one frame, its <c>IDAT</c>, over the whole canvas, played once.
    /// </summary>
    private static (PngHeader Header, PngPalette Palette, List<(ApngFrameControl Control, List<PngChunk> Data)> Frames, int PlayCount)
        ReadAnimation(ReadOnlySpan<byte> data)
    {
        var reader = new PngChunkReader(data);
        if (!reader.TryNext(out var first) || first.Type != PngChunk.Ihdr)
            throw new ImageDecodeException("PNG does not start with IHDR.");

        var header = PngHeader.Parse(data.Slice(first.DataOffset, first.DataLength));
        var palette = new PngPalette();
        var frames = new List<(ApngFrameControl Control, List<PngChunk> Data)>();
        var idat = new List<PngChunk>();
        var animated = false;
        var playCount = 1;
        while (reader.TryNext(out var chunk))
        {
            var body = data.Slice(chunk.DataOffset, chunk.DataLength);
            switch (chunk.Type)
            {
                case PngChunk.Plte:
                    palette.ReadPlte(body);
                    break;
                case PngChunk.Trns:
                    palette.ReadTrns(header.ColorType, body);
                    break;
                case PngChunk.Actl:
                    if (body.Length != 8)
                        throw new ImageDecodeException($"APNG: the acTL chunk is {body.Length} bytes, not 8.");
                    animated = true;
                    playCount = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(body[4..]), int.MaxValue);
                    break;
                case PngChunk.Fctl:
                    frames.Add((ApngFrameControl.Parse(body, header.Width, header.Height), []));
                    break;
                case PngChunk.Idat:
                    idat.Add(chunk);
                    // The IDAT is the first frame when an fcTL comes before it; otherwise it is the default image.
                    if (frames.Count == 1)
                        frames[0].Data.Add(chunk);
                    break;
                case PngChunk.Fdat:
                    if (body.Length < 4)
                        throw new ImageDecodeException("APNG: an fdAT chunk has no sequence number.");
                    if (frames.Count == 0)
                        throw new ImageDecodeException("APNG: frame data comes before any frame control.");
                    frames[^1].Data.Add(new PngChunk(chunk.Type, chunk.DataOffset + 4, chunk.DataLength - 4));
                    break;
            }
        }

        if (animated && frames.Count > 0)
            return (header, palette, frames, playCount);
        if (idat.Count == 0)
            throw new ImageDecodeException("PNG has no IDAT chunk.");
        return (header, palette, [(new ApngFrameControl(header.Width, header.Height, 0, 0, TimeSpan.Zero, 0, 0), idat)], 1);
    }
}
