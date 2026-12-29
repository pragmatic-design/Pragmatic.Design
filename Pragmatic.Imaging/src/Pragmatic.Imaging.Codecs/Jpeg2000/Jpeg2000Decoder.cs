using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     Decodes JPEG 2000 (ITU-T T.800): a J2K codestream or a JP2 file around one. Each tile in turn: its packets (Tier-2,
///     every progression order, precincts, packed headers), its code-blocks (Tier-1, every code-block style, regions of
///     interest), dequantization, the 5/3 or 9/7 inverse wavelet and the colour transform; then the DC level shift, and for
///     a JP2 file its palette and channel definitions.
/// </summary>
internal static class Jpeg2000Decoder
{
    /// <summary>The samples the components may have together unless the caller says otherwise: 2^28.</summary>
    public const long DefaultMaxPixels = 1L << 28;

    /// <summary>
    ///     Decodes <paramref name="data" />, a J2K codestream or a JP2 file, whose components may have
    ///     <paramref name="maxPixels" /> samples together; <paramref name="checkpoint" /> runs as the decoding goes, after
    ///     each code-block and every thousand packets, and may throw to stop it.
    /// </summary>
    /// <exception cref="ImageDecodeException">The data is malformed, past the limit, or uses what this decoder does not read.</exception>
    public static Jpeg2000Image Decode(ReadOnlyMemory<byte> data, long maxPixels = DefaultMaxPixels, Action? checkpoint = null)
    {
        if (!Jpeg2000File.IsFile(data.Span))
            return DecodeCodestream(data, maxPixels, checkpoint);
        var file = Jpeg2000File.Read(data);
        return file.Apply(DecodeCodestream(file.Codestream, maxPixels, checkpoint));
    }

    /// <summary>
    ///     The size of the image from the header alone: the image area of the SIZ marker of a codestream, the image header box
    ///     of a JP2 file. The bytes may be the start of the file.
    /// </summary>
    /// <exception cref="ImageDecodeException">The header is not there or is malformed.</exception>
    public static (int Width, int Height) Identify(ReadOnlySpan<byte> data)
    {
        if (Jpeg2000File.IsFile(data))
            return Jpeg2000File.Identify(data);
        // SOC, then SIZ: Lsiz, Rsiz, then Xsiz, Ysiz, XOsiz and YOsiz (A.5.1).
        if (data.Length < 24 || data[0] != 0xFF || data[1] != 0x4F || data[2] != 0xFF || data[3] != 0x51)
            throw new ImageDecodeException("JPEG 2000: the codestream does not start with SOC and SIZ.");
        long x1 = BinaryPrimitives.ReadUInt32BigEndian(data[8..]), y1 = BinaryPrimitives.ReadUInt32BigEndian(data[12..]);
        long x0 = BinaryPrimitives.ReadUInt32BigEndian(data[16..]), y0 = BinaryPrimitives.ReadUInt32BigEndian(data[20..]);
        if (x0 >= x1 || y0 >= y1 || x1 - x0 > int.MaxValue || y1 - y0 > int.MaxValue)
            throw new ImageDecodeException($"JPEG 2000: the SIZ marker declares an image area from ({x0}, {y0}) to ({x1}, {y1}).");
        return ((int)(x1 - x0), (int)(y1 - y0));
    }

    /// <summary>The range of each packet header in the packet data of tile 0, as the packets are read; for the tests that move them.</summary>
    internal static IReadOnlyList<Range> PacketHeaders(ReadOnlyMemory<byte> codestream)
    {
        var header = Jpeg2000CodestreamReader.Read(codestream, DefaultMaxPixels);
        var tile = header.Tiles[0] ?? throw new ImageDecodeException("JPEG 2000: the codestream has no tile-part of tile 0.");
        var area = header.Siz.Tile(0);
        var ranges = new List<Range>();
        new Jpeg2000PacketReader(tile, Components(header.Siz, tile, area), area) { HeaderRanges = ranges }.ReadAll(null);
        return ranges;
    }

    private static Jpeg2000Image DecodeCodestream(ReadOnlyMemory<byte> codestream, long maxPixels, Action? checkpoint)
    {
        var header = Jpeg2000CodestreamReader.Read(codestream, maxPixels);
        var siz = header.Siz;
        var areas = new (long X0, long Y0, int Width, int Height)[siz.Components.Length];
        for (var c = 0; c < areas.Length; c++)
        {
            var info = siz.Components[c];
            long x0 = Jpeg2000Siz.CeilDiv(siz.X0, info.Dx), y0 = Jpeg2000Siz.CeilDiv(siz.Y0, info.Dy);
            areas[c] = (x0, y0, (int)(Jpeg2000Siz.CeilDiv(siz.X1, info.Dx) - x0), (int)(Jpeg2000Siz.CeilDiv(siz.Y1, info.Dy) - y0));
        }

        // Rented by the first tile that writes to them, or taken over from a tile that covers the whole component; a
        // component no tile wrote is zero. The image hands them back to the pool when it is disposed, and here they go back
        // at once when the decoding fails.
        var samples = new Jpeg2000Plane?[areas.Length];
        try
        {
            var blocks = new Jpeg2000BlockDecoder();
            foreach (var tile in header.Tiles)
            {
                if (tile is not null)
                    DecodeTile(siz, tile, blocks, areas, samples, checkpoint);
            }

            var outputs = new Jpeg2000Component[areas.Length];
            for (var c = 0; c < outputs.Length; c++)
            {
                var (x0, y0, width, height) = areas[c];
                outputs[c] = new Jpeg2000Component(width, height, siz.Components[c], samples[c] ??= Zeroed(width * height), x0, y0);
            }

            return new Jpeg2000Image((int)(siz.X1 - siz.X0), (int)(siz.Y1 - siz.Y0), outputs) { X0 = siz.X0, Y0 = siz.Y0 };
        }
        catch
        {
            foreach (var plane in samples)
                plane?.Dispose();
            throw;
        }
    }

    private static Jpeg2000TileComponent[] Components(Jpeg2000Siz siz, Jpeg2000TileHeader tile, (long X0, long Y0, long X1, long Y1) area)
    {
        // A tile lays out at most an eighth of a part per sample, and a few thousand besides: legitimate layouts stay far below,
        // and one that declares a precinct or code-block per sample is refused before it is allocated.
        long samples = 0;
        foreach (var info in siz.Components)
            samples += (Jpeg2000Siz.CeilDiv(area.X1, info.Dx) - Jpeg2000Siz.CeilDiv(area.X0, info.Dx)) * (Jpeg2000Siz.CeilDiv(area.Y1, info.Dy) - Jpeg2000Siz.CeilDiv(area.Y0, info.Dy));
        var maxParts = samples / 8 + 4096;
        long parts = 0;
        var components = new Jpeg2000TileComponent[siz.Components.Length];
        for (var c = 0; c < components.Length; c++)
            components[c] = new Jpeg2000TileComponent(siz, area, c, tile.Styles[c], tile.Quantizations[c], tile.RoiShifts[c], ref parts, maxParts);
        return components;
    }

    private static void DecodeTile(Jpeg2000Siz siz, Jpeg2000TileHeader tile, Jpeg2000BlockDecoder blocks, (long X0, long Y0, int Width, int Height)[] areas,
        Jpeg2000Plane?[] samples, Action? checkpoint)
    {
        var area = siz.Tile(tile.Index);
        var components = Components(siz, tile, area);
        new Jpeg2000PacketReader(tile, components, area).ReadAll(checkpoint);

        // One buffer per component, its samples integers for the 5/3 wavelet and, for the 9/7, floats in the same bits:
        // rounded in place at the end, the buffer is then the component's output either way.
        var buffers = new Jpeg2000Plane[components.Length];
        try
        {
            for (var c = 0; c < components.Length; c++)
                buffers[c] = Decode(components[c], blocks, tile.Data, checkpoint);

            if (tile.MultipleComponentTransform)
                InverseColourTransform(components, buffers);

            for (var c = 0; c < components.Length; c++)
            {
                var component = components[c];
                var buffer = buffers[c];
                if (!component.Style.IsReversible)
                    Round(buffer.Floats, buffer.Span);
                var target = areas[c];
                var info = siz.Components[c];
                if (samples[c] is null && component.Width == target.Width && component.Height == target.Height)
                {
                    ShiftAndClamp(buffer.Span, info);
                    samples[c] = buffer;
                    continue;
                }

                var output = (samples[c] ??= Zeroed(target.Width * target.Height)).Span;
                var left = (int)(component.X0 - target.X0);
                var top = (int)(component.Y0 - target.Y0);
                var source = buffer.Span;
                for (var y = 0; y < component.Height; y++)
                {
                    var row = output.Slice((top + y) * target.Width + left, component.Width);
                    source.Slice(y * component.Width, component.Width).CopyTo(row);
                    ShiftAndClamp(row, info);
                }
            }
        }
        finally
        {
            // A buffer taken over as a component's samples stays; every other one is spent, and one the decoding did not
            // reach is null.
            for (var c = 0; c < buffers.Length; c++)
            {
                if (buffers[c] is { } buffer && !ReferenceEquals(buffer, samples[c]))
                    buffer.Dispose();
            }
        }
    }

    private static Jpeg2000Plane Zeroed(int length)
    {
        var samples = new Jpeg2000Plane(length);
        samples.Span.Clear();
        return samples;
    }

    // Rounded to the nearest, ties to even, as OpenJPEG rounds; a vector at a time, the rest one by one. The source and
    // the target may be the same memory: each sample is read before it is written.
    private static void Round(ReadOnlySpan<float> source, Span<int> target)
    {
        var i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            Vector<float> low = new(int.MinValue / 2), high = new(int.MaxValue / 2);
            for (; i <= source.Length - Vector<float>.Count; i += Vector<float>.Count)
                Vector.ConvertToInt32(Vector.Min(Vector.Max(Vector.Round(new Vector<float>(source[i..])), low), high)).CopyTo(target[i..]);
        }

        for (; i < source.Length; i++)
            target[i] = (int)Math.Clamp(MathF.Round(source[i]), int.MinValue / 2, int.MaxValue / 2);
    }

    // A tile-component's code-blocks into its buffer, then the inverse wavelet: the 5/3 on the integers, the 9/7 on the
    // floats the same buffer holds.
    private static Jpeg2000Plane Decode(Jpeg2000TileComponent component, Jpeg2000BlockDecoder blocks, ReadOnlyMemory<byte> data, Action? checkpoint)
    {
        var buffer = Buffer(component);
        try
        {
            DecodeBlocks(component, blocks, data, checkpoint, buffer.Span);
            if (component.Style.IsReversible)
                Jpeg2000Wavelet.Reversible(buffer.Span, component.Width, component.Resolutions);
            else
                Jpeg2000Wavelet.Irreversible(buffer.Floats, component.Width, component.Resolutions);
            return buffer;
        }
        catch
        {
            buffer.Dispose();
            throw;
        }
    }

    // DecodeBlocks writes every code-block whole, and the code-blocks of the bands tile the component (B.5 to B.7): the
    // buffer is left as the pool hands it unless their samples do not add up to the component's, when it is cleared.
    private static Jpeg2000Plane Buffer(Jpeg2000TileComponent component)
    {
        var length = component.Width * component.Height;
        var buffer = new Jpeg2000Plane(length);
        long covered = 0;
        foreach (var resolution in component.Resolutions)
        {
            foreach (var band in resolution.Bands)
            {
                foreach (var block in band.CodeBlocks)
                    covered += (long)block.Width * block.Height;
            }
        }

        if (covered != length)
            buffer.Span.Clear();
        return buffer;
    }

    // Each code-block with passes, decoded, its region of interest shifted back down (H.1), and put in its place in the
    // component's buffer: halved for the 5/3 wavelet, scaled by half the step size into floats for the 9/7. A block no
    // packet included is zero, in either form.
    private static void DecodeBlocks(Jpeg2000TileComponent component, Jpeg2000BlockDecoder blocks, ReadOnlyMemory<byte> data, Action? checkpoint,
        Span<int> buffer)
    {
        var guard = component.Quantization.GuardBits;
        var shift = component.RoiShift;
        var width = component.Width;
        var reversible = component.Style.IsReversible;
        foreach (var resolution in component.Resolutions)
        {
            foreach (var band in resolution.Bands)
            {
                // Equation E-3, halved for the extra bit Tier-1 keeps.
                var scale = 0.5f * (1 + band.Mantissa / 2048f) * MathF.Pow(2, component.Info.Precision + band.GainBits - band.Exponent);
                foreach (var block in band.CodeBlocks)
                {
                    if (block.Passes == 0)
                    {
                        for (var j = 0; j < block.Height; j++)
                            buffer.Slice((band.BufferY + block.Y0 + j) * width + band.BufferX + block.X0, block.Width).Clear();
                        continue;
                    }

                    var coefficients = blocks.Decode(block, band.Kind, guard + band.Exponent - 1 + shift, component.Style.CodeBlockStyle, data);
                    if (shift > 0)
                        ShiftRegionDown(coefficients, shift);
                    for (var j = 0; j < block.Height; j++)
                    {
                        var row = buffer.Slice((band.BufferY + block.Y0 + j) * width + band.BufferX + block.X0, block.Width);
                        var source = coefficients.Slice(j * block.Width, block.Width);
                        if (reversible)
                            Halve(source, row);
                        else
                            Scale(source, MemoryMarshal.Cast<int, float>(row), scale);
                    }

                    checkpoint?.Invoke();
                }
            }
        }
    }

    // Halved toward zero, as integer division rounds: a negative odd value has 1 added before the shift.
    private static void Halve(ReadOnlySpan<int> source, Span<int> target)
    {
        var i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            for (; i <= source.Length - Vector<int>.Count; i += Vector<int>.Count)
            {
                var value = new Vector<int>(source[i..]);
                Vector.ShiftRightArithmetic(value + Vector.ShiftRightLogical(value, 31), 1).CopyTo(target[i..]);
            }
        }

        for (; i < source.Length; i++)
            target[i] = source[i] / 2;
    }

    private static void Scale(ReadOnlySpan<int> source, Span<float> target, float scale)
    {
        var i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            for (; i <= source.Length - Vector<int>.Count; i += Vector<int>.Count)
                (Vector.ConvertToSingle(new Vector<int>(source[i..])) * scale).CopyTo(target[i..]);
        }

        for (; i < source.Length; i++)
            target[i] = source[i] * scale;
    }

    // A coefficient at or above the shift's threshold belongs to the region of interest, coded that many bit-planes up.
    private static void ShiftRegionDown(Span<int> coefficients, int shift)
    {
        if (shift >= 31)
        {
            coefficients.Clear();
            return;
        }

        var threshold = 1 << shift;
        for (var i = 0; i < coefficients.Length; i++)
        {
            var value = coefficients[i];
            var magnitude = Math.Abs(value);
            if (magnitude >= threshold)
                coefficients[i] = value < 0 ? -(magnitude >> shift) : magnitude >> shift;
        }
    }

    private static void InverseColourTransform(Jpeg2000TileComponent[] tile, Jpeg2000Plane[] buffers)
    {
        if (tile[0].Width != tile[1].Width || tile[0].Width != tile[2].Width || tile[0].Height != tile[1].Height || tile[0].Height != tile[2].Height)
            throw new ImageDecodeException("JPEG 2000: the colour transform applies to three components of different sizes.");
        bool first = tile[0].Style.IsReversible, second = tile[1].Style.IsReversible, third = tile[2].Style.IsReversible;
        if (first != second || first != third)
            throw new ImageDecodeException("JPEG 2000: the colour transform applies to components coded with different wavelets.");
        if (first)
            Jpeg2000ColourTransform.Reversible(buffers[0].Span, buffers[1].Span, buffers[2].Span);
        else
            Jpeg2000ColourTransform.Irreversible(buffers[0].Floats, buffers[1].Floats, buffers[2].Floats);
    }

    // The DC level shift of an unsigned component (G.1.2), then each sample into the range of its precision.
    private static void ShiftAndClamp(Span<int> samples, Jpeg2000ComponentInfo info)
    {
        int low, high, shift;
        if (info.IsSigned)
        {
            low = -(1 << (info.Precision - 1));
            high = (1 << (info.Precision - 1)) - 1;
            shift = 0;
        }
        else
        {
            low = 0;
            high = (1 << info.Precision) - 1;
            shift = 1 << (info.Precision - 1);
        }

        var i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            Vector<int> offset = new(shift), floor = new(low), ceiling = new(high);
            for (; i <= samples.Length - Vector<int>.Count; i += Vector<int>.Count)
                Vector.Min(Vector.Max(new Vector<int>(samples[i..]) + offset, floor), ceiling).CopyTo(samples[i..]);
        }

        for (; i < samples.Length; i++)
            samples[i] = Math.Clamp(samples[i] + shift, low, high);
    }
}
