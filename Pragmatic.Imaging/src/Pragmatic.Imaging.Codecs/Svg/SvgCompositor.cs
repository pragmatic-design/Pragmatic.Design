namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>A layer drawn over the image beneath it, straight 8-bit RGBA both, the layer's alpha scaled by an opacity: source-over, rounded.</summary>
internal static class SvgCompositor
{
    public static void Over(PixelBuffer target, PixelBuffer layer, float opacity)
    {
        var scale = Math.Clamp(opacity, 0, 1);
        if (scale <= 0)
            return;
        for (var y = 0; y < target.Height; y++)
        {
            var source = layer.Row(y);
            var destination = target.Row(y);
            for (var x = 0; x < source.Length; x += 4)
            {
                var sa = source[x + 3] * scale / 255f;
                if (sa <= 0)
                    continue;
                var da = destination[x + 3] / 255f;
                var oa = sa + da * (1 - sa);
                for (var c = 0; c < 3; c++)
                {
                    var colour = (source[x + c] * sa + destination[x + c] * da * (1 - sa)) / oa;
                    destination[x + c] = (byte)MathF.Round(colour);
                }

                destination[x + 3] = (byte)MathF.Round(oa * 255);
            }
        }
    }
}
