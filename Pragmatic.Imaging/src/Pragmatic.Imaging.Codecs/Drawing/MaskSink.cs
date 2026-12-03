namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>Writes a row of coverage into a grey mask, 0 to 255, rounded.</summary>
internal readonly struct MaskSink(PixelBuffer mask) : ICoverageSink
{
    public void Row(int y, int left, ReadOnlySpan<float> coverage)
    {
        var row = mask.Row(y).Slice(left, coverage.Length);
        for (var x = 0; x < coverage.Length; x++)
            row[x] = (byte)Math.Clamp(coverage[x] * 255f + 0.5f, 0f, 255f);
    }
}
