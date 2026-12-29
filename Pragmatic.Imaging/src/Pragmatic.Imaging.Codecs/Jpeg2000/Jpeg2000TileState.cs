namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The markers of one header, the main header's or a tile's, as they are read: what a tile's override is null where the
///     tile says nothing, and the main header's fills in. Then the packet data and packed headers a tile's tile-parts bring.
/// </summary>
internal sealed class Jpeg2000TileState(int components)
{
    public Jpeg2000Cod? Cod { get; set; }
    public Jpeg2000CodingStyle?[] Coc { get; } = new Jpeg2000CodingStyle?[components];
    public Jpeg2000Quantization? Qcd { get; set; }
    public Jpeg2000Quantization?[] Qcc { get; } = new Jpeg2000Quantization?[components];
    public int?[] Rgn { get; } = new int?[components];
    public List<Jpeg2000ProgressionChange> Poc { get; } = [];

    /// <summary>The packet data of each tile-part, in the order they come.</summary>
    public List<ReadOnlyMemory<byte>> Parts { get; } = [];

    /// <summary>The bodies of PPT markers, by their index Zppt.</summary>
    public List<(int Index, ReadOnlyMemory<byte> Headers)> Ppt { get; } = [];

    /// <summary>The packet headers a PPM marker gives this tile's tile-parts, in their order.</summary>
    public List<ReadOnlyMemory<byte>> Ppm { get; } = [];

    /// <summary>
    ///     The tile's header, its markers taking precedence over <paramref name="main" />'s as A.6 orders them: a tile's COC
    ///     over its COD, its COD over the main COC, the main COC over the main COD; and the same for QCC and QCD.
    /// </summary>
    public Jpeg2000TileHeader Resolve(int index, Jpeg2000TileState main)
    {
        var cod = Cod ?? main.Cod!;
        var styles = new Jpeg2000CodingStyle[Coc.Length];
        var quantizations = new Jpeg2000Quantization[Coc.Length];
        var shifts = new int[Coc.Length];
        for (var c = 0; c < styles.Length; c++)
        {
            styles[c] = Coc[c] ?? Cod?.Style ?? main.Coc[c] ?? main.Cod!.Style;
            quantizations[c] = Qcc[c] ?? Qcd ?? main.Qcc[c] ?? main.Qcd!;
            shifts[c] = Rgn[c] ?? main.Rgn[c] ?? 0;
        }

        var maxResolutions = styles.Max(s => s.Levels) + 1;
        Jpeg2000ProgressionChange[] progressions = Poc.Count > 0 ? [.. Poc] : main.Poc.Count > 0 ? [.. main.Poc] : [new(0, 0, cod.Layers, maxResolutions, Coc.Length, cod.Progression)];
        return new Jpeg2000TileHeader(index, cod, styles, quantizations, shifts, progressions, Join(Parts), PackedHeaders());
    }

    private ReadOnlyMemory<byte>? PackedHeaders()
    {
        if (Ppm.Count > 0)
            return Join(Ppm);
        if (Ppt.Count > 0)
            return Join([.. Ppt.OrderBy(p => p.Index).Select(p => p.Headers)]);
        return null;
    }

    public static ReadOnlyMemory<byte> Join(List<ReadOnlyMemory<byte>> parts)
    {
        if (parts.Count == 1)
            return parts[0];
        var joined = new byte[parts.Sum(p => p.Length)];
        var offset = 0;
        foreach (var part in parts)
        {
            part.Span.CopyTo(joined.AsSpan(offset));
            offset += part.Length;
        }

        return joined;
    }
}
