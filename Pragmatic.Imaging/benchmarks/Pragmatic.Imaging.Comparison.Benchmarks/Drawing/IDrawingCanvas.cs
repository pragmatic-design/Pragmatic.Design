using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Drawing;

/// <summary>A library's canvas of <see cref="SceneSet.Size" /> pixels square, drawing the scenes of a <see cref="SceneSet" />.</summary>
internal interface IDrawingCanvas : IDisposable
{
    /// <summary>Clear the canvas to white and draw <paramref name="scene" /> on it.</summary>
    void Draw(DrawingScene scene);

    /// <summary>The canvas as unpremultiplied RGBA, for the check against the other library.</summary>
    RgbaImage Snapshot();
}
