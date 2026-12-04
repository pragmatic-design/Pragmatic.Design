using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     Where a part of the document is drawn: the image, and the clip it is drawn through, built from the device-space
///     paths that bound it (a nested viewport, a clip path), each intersected with the ones before it.
/// </summary>
internal sealed class SvgCanvas(PixelBuffer target, IReadOnlyList<(VectorPath Path, FillRule Rule)> clips) : IDisposable
{
    private ClipMask? _mask;
    private bool _built;

    public PixelBuffer Target { get; } = target;

    public IReadOnlyList<(VectorPath Path, FillRule Rule)> Clips { get; } = clips;

    /// <summary>The mask the clips make, null when there is none; built on the first draw that needs it.</summary>
    public ClipMask? Mask
    {
        get
        {
            if (_built)
                return _mask;
            _built = true;
            for (var i = 0; i < Clips.Count; i++)
            {
                var (path, rule) = Clips[i];
                if (_mask is null)
                    _mask = ClipMask.FromPath(Target.Width, Target.Height, path, rule);
                else
                    _mask.Intersect(path, rule);
            }

            return _mask;
        }
    }

    /// <summary>The same image drawn through one more clip.</summary>
    public SvgCanvas ClippedBy(VectorPath path, FillRule rule) => new(Target, [.. Clips, (path, rule)]);

    /// <summary>A transparent image the size of this one, drawn through the same clips.</summary>
    public SvgCanvas Layer()
    {
        var layer = new PixelBuffer(Target.Width, Target.Height);
        layer.Pixels.Clear();
        return new SvgCanvas(layer, Clips);
    }

    public void Dispose() => _mask?.Dispose();
}
