namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     Decodes a JPEG 2000 codestream (ITU-T T.800): the main and tile-part headers, the packets (Tier-2), the code-blocks
///     (Tier-1, every code-block style), dequantization, the 5/3 or 9/7 inverse wavelet, the reversible or irreversible
///     colour transform, and the DC level shift.
/// </summary>
/// <remarks>
///     It reads one tile, one precinct per resolution and the layer-resolution-component-position order, and refuses
///     what it does not read by name. Tiles, precincts, the other progressions, regions of interest and the JP2
///     container are still to come.
/// </remarks>
internal static class Jpeg2000Decoder
{
    /// <summary>The samples the components may have together unless the caller says otherwise: 2^28.</summary>
    public const long DefaultMaxPixels = 1L << 28;

    /// <summary>
    ///     Decodes <paramref name="codestream" />, whose components may have <paramref name="maxPixels" /> samples
    ///     together; <paramref name="checkpoint" /> runs after each code-block, and may throw to stop the decoding.
    /// </summary>
    /// <exception cref="ImageDecodeException">The codestream is malformed, past the limit, or uses what this decoder does not read.</exception>
    public static Jpeg2000Image Decode(ReadOnlyMemory<byte> codestream, long maxPixels = DefaultMaxPixels, Action? checkpoint = null)
    {
        var header = Jpeg2000CodestreamReader.Read(codestream, maxPixels);
        var siz = header.Siz;
        var tile = new Jpeg2000TileComponent[siz.Components.Length];
        for (var c = 0; c < tile.Length; c++)
            tile[c] = new Jpeg2000TileComponent(siz, c, header.Styles[c], header.Quantizations[c]);
        new Jpeg2000PacketReader(header, tile).ReadAll();

        var blocks = new Jpeg2000BlockDecoder();
        var integers = new int[tile.Length][];
        var reals = new float[tile.Length][];
        for (var c = 0; c < tile.Length; c++)
        {
            var component = tile[c];
            if (component.Style.IsReversible)
                integers[c] = DecodeReversible(component, blocks, header.TileData, checkpoint);
            else
                reals[c] = DecodeIrreversible(component, blocks, header.TileData, checkpoint);
        }

        if (header.MultipleComponentTransform)
            InverseColourTransform(tile, integers, reals);

        var components = new Jpeg2000Component[tile.Length];
        for (var c = 0; c < tile.Length; c++)
        {
            var component = tile[c];
            var samples = integers[c] ?? new int[component.Width * component.Height];
            if (reals[c] is { } real)
            {
                // Rounded to the nearest, ties to even, as OpenJPEG rounds.
                for (var i = 0; i < samples.Length; i++)
                    samples[i] = (int)Math.Clamp(MathF.Round(real[i]), int.MinValue / 2, int.MaxValue / 2);
            }

            ShiftAndClamp(samples, component.Info);
            components[c] = new Jpeg2000Component(component.Width, component.Height, component.Info, samples);
        }

        return new Jpeg2000Image((int)(siz.X1 - siz.X0), (int)(siz.Y1 - siz.Y0), components);
    }

    private static int[] DecodeReversible(Jpeg2000TileComponent component, Jpeg2000BlockDecoder blocks, ReadOnlyMemory<byte> data,
        Action? checkpoint)
    {
        var buffer = new int[component.Width * component.Height];
        foreach (var (band, block, coefficients) in Blocks(component, blocks, data, checkpoint))
        {
            for (var j = 0; j < block.Height; j++)
            {
                var row = buffer.AsSpan((band.BufferY + block.Y0 + j) * component.Width + band.BufferX + block.X0, block.Width);
                var source = coefficients.Span.Slice(j * block.Width, block.Width);
                for (var i = 0; i < row.Length; i++)
                    row[i] = source[i] / 2;
            }
        }

        Jpeg2000Wavelet.Reversible(buffer, component.Width, component.Resolutions);
        return buffer;
    }

    private static float[] DecodeIrreversible(Jpeg2000TileComponent component, Jpeg2000BlockDecoder blocks, ReadOnlyMemory<byte> data,
        Action? checkpoint)
    {
        var buffer = new float[component.Width * component.Height];
        foreach (var (band, block, coefficients) in Blocks(component, blocks, data, checkpoint))
        {
            // Equation E-3, halved for the extra bit Tier-1 keeps.
            var range = component.Info.Precision + band.GainBits;
            var scale = 0.5f * (1 + band.Mantissa / 2048f) * MathF.Pow(2, range - band.Exponent);
            for (var j = 0; j < block.Height; j++)
            {
                var row = buffer.AsSpan((band.BufferY + block.Y0 + j) * component.Width + band.BufferX + block.X0, block.Width);
                var source = coefficients.Span.Slice(j * block.Width, block.Width);
                for (var i = 0; i < row.Length; i++)
                    row[i] = source[i] * scale;
            }
        }

        Jpeg2000Wavelet.Irreversible(buffer, component.Width, component.Resolutions);
        return buffer;
    }

    // Each code-block with passes, decoded; the coefficients are valid until the next one is.
    private static IEnumerable<(Jpeg2000Band Band, Jpeg2000CodeBlock Block, ReadOnlyMemory<int> Coefficients)> Blocks(
        Jpeg2000TileComponent component, Jpeg2000BlockDecoder blocks, ReadOnlyMemory<byte> data, Action? checkpoint)
    {
        var guard = component.Quantization.GuardBits;
        foreach (var resolution in component.Resolutions)
        {
            foreach (var band in resolution.Bands)
            {
                foreach (var block in band.CodeBlocks)
                {
                    if (block.Passes == 0)
                        continue;
                    var coefficients = blocks.Decode(block, band.Kind, guard + band.Exponent - 1, component.Style.CodeBlockStyle, data).ToArray();
                    checkpoint?.Invoke();
                    yield return (band, block, coefficients);
                }
            }
        }
    }

    private static void InverseColourTransform(Jpeg2000TileComponent[] tile, int[][] integers, float[][] reals)
    {
        if (tile[0].Width != tile[1].Width || tile[0].Width != tile[2].Width || tile[0].Height != tile[1].Height || tile[0].Height != tile[2].Height)
            throw new ImageDecodeException("JPEG 2000: the colour transform applies to three components of different sizes.");
        if (integers[0] is not null && integers[1] is not null && integers[2] is not null)
            Jpeg2000ColourTransform.Reversible(integers[0], integers[1], integers[2]);
        else if (reals[0] is not null && reals[1] is not null && reals[2] is not null)
            Jpeg2000ColourTransform.Irreversible(reals[0], reals[1], reals[2]);
        else
            throw new ImageDecodeException("JPEG 2000: the colour transform applies to components coded with different wavelets.");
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

        for (var i = 0; i < samples.Length; i++)
            samples[i] = Math.Clamp(samples[i] + shift, low, high);
    }
}
