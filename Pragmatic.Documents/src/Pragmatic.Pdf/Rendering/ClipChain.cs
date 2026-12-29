using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     The clip of a graphics state (ISO 32000-1 §8.5.4): the device-space paths it has been narrowed by, each a link to the one
///     before, and the mask they make, drawn on the first paint that needs it. A link is shared by the states saved after it
///     was made and owned by the scope that made it: restoring a state gives back the links made since, and their masks.
/// </summary>
internal sealed class ClipChain(ClipChain? parent, VectorPath path, FillRule rule, int width, int height) : IDisposable
{
    private ClipMask? _mask;

    public ClipChain? Parent { get; } = parent;

    /// <summary>The mask of every path from the first link to this one, each intersected with those before it.</summary>
    public ClipMask Mask
    {
        get
        {
            if (_mask is not null)
                return _mask;
            var links = new Stack<ClipChain>();
            for (var link = this; link is not null; link = link.Parent)
                links.Push(link);
            var first = links.Pop();
            _mask = ClipMask.FromPath(width, height, first.Path, first.Rule);
            while (links.Count > 0)
            {
                var next = links.Pop();
                _mask.Intersect(next.Path, next.Rule);
            }

            return _mask;
        }
    }

    private VectorPath Path { get; } = path;

    private FillRule Rule { get; } = rule;

    /// <summary>Gives back the masks of this link and of the links before it, up to <paramref name="kept" />, which stays.</summary>
    public static void ReleaseUpTo(ClipChain? from, ClipChain? kept)
    {
        for (var link = from; link is not null && !ReferenceEquals(link, kept); link = link.Parent)
            link.Dispose();
    }

    public void Dispose()
    {
        _mask?.Dispose();
        _mask = null;
    }
}
