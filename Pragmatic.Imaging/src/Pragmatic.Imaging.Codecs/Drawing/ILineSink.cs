using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>Receives a flattened path, one straight line at a time, each contour closed.</summary>
internal interface ILineSink
{
    void Add(Vector2 from, Vector2 to);
}
