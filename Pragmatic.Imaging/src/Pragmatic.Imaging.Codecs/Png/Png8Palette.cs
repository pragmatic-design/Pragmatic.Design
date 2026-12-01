using Pragmatic.Imaging.Codecs.Gif;

namespace Pragmatic.Imaging.Codecs.Png;

/// <summary>
///     The palette and the indices of an indexed PNG. An image of at most 256 colours, alpha counted (every fully transparent
///     pixel is one colour, as its colour does not show), gets exactly those, each with its alpha: nothing is lost. More
///     colours take the GIF encoder's palette, Wu's refined by Lloyd's iterations, optionally dithered, where alpha is none or
///     full: a translucent pixel is drawn opaque.
/// </summary>
internal static class Png8Palette
{
    private const int Slots = 1024;

    /// <returns>The entries written to <paramref name="palette" /> (R, G, B) and <paramref name="alphas" />.</returns>
    public static int Build(ReadOnlySpan<byte> rgba, int width, bool dither, Span<byte> palette, Span<byte> alphas, Span<byte> indices)
    {
        Span<uint> keys = stackalloc uint[257];
        var distinct = Distinct(rgba, keys);
        if (distinct <= 256)
            return Exact(rgba, keys[..distinct], palette, alphas, indices);

        var (entries, transparent) = GifPalette.Build(rgba, width, dither, palette, indices);
        alphas[..entries].Fill(byte.MaxValue);
        if (transparent >= 0)
            alphas[transparent] = 0;
        return entries;
    }

    /// <summary>
    ///     Reorders the palette so the entries that are not opaque come first, as <c>tRNS</c> then lists only those, and
    ///     renumbers the indices to match.
    /// </summary>
    /// <returns>How many entries are not opaque.</returns>
    public static int TranslucentFirst(Span<byte> palette, Span<byte> alphas, int entries, Span<byte> indices)
    {
        Span<byte> order = stackalloc byte[256];
        Span<byte> renumbered = stackalloc byte[256];
        var count = 0;
        for (var k = 0; k < entries; k++)
        {
            if (alphas[k] != byte.MaxValue)
                order[count++] = (byte)k;
        }

        var translucent = count;
        for (var k = 0; k < entries; k++)
        {
            if (alphas[k] == byte.MaxValue)
                order[count++] = (byte)k;
        }

        Span<byte> oldPalette = stackalloc byte[256 * 3];
        Span<byte> oldAlphas = stackalloc byte[256];
        palette[..(entries * 3)].CopyTo(oldPalette);
        alphas[..entries].CopyTo(oldAlphas);
        for (var k = 0; k < entries; k++)
        {
            var from = order[k];
            renumbered[from] = (byte)k;
            oldPalette.Slice(from * 3, 3).CopyTo(palette[(k * 3)..]);
            alphas[k] = oldAlphas[from];
        }

        if (translucent > 0)
        {
            for (var i = 0; i < indices.Length; i++)
                indices[i] = renumbered[indices[i]];
        }

        return translucent;
    }

    // Alpha in the top byte, so sorting puts the least opaque first; a transparent pixel is key 0 whatever its colour.
    private static uint KeyOf(ReadOnlySpan<byte> rgba, int p) =>
        rgba[p + 3] == 0 ? 0u : ((uint)rgba[p + 3] << 24) | ((uint)rgba[p] << 16) | ((uint)rgba[p + 1] << 8) | rgba[p + 2];

    // Up to 257 distinct colours, in an open-addressed set; 257 means there are more than 256.
    private static int Distinct(ReadOnlySpan<byte> rgba, Span<uint> found)
    {
        Span<uint> set = stackalloc uint[Slots];
        Span<bool> used = stackalloc bool[Slots];
        var count = 0;
        for (var p = 0; p < rgba.Length; p += 4)
        {
            var key = KeyOf(rgba, p);
            var slot = (int)((key * 2654435761u) >> 22);
            while (used[slot] && set[slot] != key)
                slot = (slot + 1) & (Slots - 1);
            if (used[slot])
                continue;
            used[slot] = true;
            set[slot] = key;
            found[count++] = key;
            if (count > 256)
                return count;
        }

        return count;
    }

    private static int Exact(ReadOnlySpan<byte> rgba, Span<uint> keys, Span<byte> palette, Span<byte> alphas, Span<byte> indices)
    {
        keys.Sort();
        for (var k = 0; k < keys.Length; k++)
        {
            palette[k * 3] = (byte)(keys[k] >> 16);
            palette[k * 3 + 1] = (byte)(keys[k] >> 8);
            palette[k * 3 + 2] = (byte)keys[k];
            alphas[k] = (byte)(keys[k] >> 24);
        }

        for (int i = 0, p = 0; p < rgba.Length; i++, p += 4)
            indices[i] = (byte)keys.BinarySearch(KeyOf(rgba, p));
        return keys.Length;
    }
}
