using System.Buffers;
using Pragmatic.Imaging.Codecs.Quantization;

namespace Pragmatic.Imaging.Codecs.Analysis;

/// <summary>
///     The few colours an image is made of: Wu's palette of the visible pixels (alpha above zero), each entry the mean of its
///     box, with the share of those pixels nearest to it, the largest first. The quantizer the GIF and PNG8 encoders use;
///     deterministic.
/// </summary>
public static class DominantColours
{
    /// <summary>At most <paramref name="count" /> colours of <paramref name="image" />; fewer when it has fewer, none when nothing in it is visible.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="count" /> is outside 1..255.</exception>
    public static IReadOnlyList<DominantColour> Of(PixelBuffer image, int count = 5)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 255);

        using var lease = new Rgba8Lease(image);
        var rgba = lease.Image.Pixels;
        Span<byte> palette = stackalloc byte[256 * 3];
        var entries = WuQuantizer.Quantize(rgba, count, palette);
        if (entries == 0)
            return [];

        var pixels = lease.Image.Width * lease.Image.Height;
        var indices = ArrayPool<byte>.Shared.Rent(pixels);
        try
        {
            // A transparent pixel takes an index past the palette, and so is not counted.
            PaletteMapper.Map(rgba, lease.Image.Width, palette, entries, entries, dither: false, indices.AsSpan(0, pixels));
            Span<int> counts = stackalloc int[256];
            foreach (var index in indices.AsSpan(0, pixels))
                counts[index]++;

            var visible = pixels - counts[entries];
            var colours = new List<DominantColour>(entries);
            for (var k = 0; k < entries; k++)
            {
                if (counts[k] > 0)
                    colours.Add(new DominantColour(new Rgba(palette[k * 3], palette[k * 3 + 1], palette[k * 3 + 2]), (double)counts[k] / visible));
            }

            colours.Sort(static (a, b) => b.Share.CompareTo(a.Share));
            return colours;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(indices);
        }
    }
}
