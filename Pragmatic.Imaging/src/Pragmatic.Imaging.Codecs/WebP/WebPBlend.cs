// Follows libwebp (BSD-3-Clause, Copyright (c) 2010 Google Inc.): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.WebP;

/// <summary>
///     A frame's row blended over the canvas the way libwebp's animation decoder blends straight RGBA (anim_decode.c,
///     BlendPixelNonPremult): its integer approximation of the "over" operator, not the exact quotient.
/// </summary>
internal static class WebPBlend
{
    public static void Over(ReadOnlySpan<uint> source, Span<uint> target)
    {
        for (var x = 0; x < source.Length; x++)
            target[x] = Pixel(source[x], target[x]);
    }

    private static uint Pixel(uint source, uint target)
    {
        var sourceAlpha = source >> 24;
        // BlendPixelRowNonPremult leaves an opaque pixel as it is: the formula would take a unit off some channels.
        if (sourceAlpha == 255)
            return source;
        if (sourceAlpha == 0)
            return target;

        var targetAlpha = target >> 24;
        // dst_factor_a, the canvas's share: (dst_a * (255 - src_a)) / 255, approximated as libwebp does.
        var targetFactor = (targetAlpha * (256 - sourceAlpha)) >> 8;
        var blendAlpha = sourceAlpha + targetFactor;
        var scale = (1u << 24) / blendAlpha;
        return Channel(source, sourceAlpha, target, targetFactor, scale, 0)
            | (Channel(source, sourceAlpha, target, targetFactor, scale, 8) << 8)
            | (Channel(source, sourceAlpha, target, targetFactor, scale, 16) << 16)
            | (blendAlpha << 24);
    }

    private static uint Channel(uint source, uint sourceAlpha, uint target, uint targetAlpha, uint scale, int shift)
    {
        var blended = ((source >> shift) & 0xFF) * sourceAlpha + ((target >> shift) & 0xFF) * targetAlpha;
        return (uint)(((ulong)blended * scale) >> 24);
    }
}
