using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Drawing;

/// <summary>
///     The scenes drawn by <see cref="ImageDrawing" /> on a <see cref="PixelBuffer" />. The paints are made once, as
///     <see cref="SkiaCanvas" /> makes its <c>SKPaint</c> objects once: an application drawing the same scene again would
///     keep them.
/// </summary>
internal sealed class PragmaticCanvas(SceneSet scenes) : IDrawingCanvas
{
    private readonly PixelBuffer _image = new(SceneSet.Size, SceneSet.Size);
    private readonly TextStyle _body = new(Font.Default, 22) { Kerning = false };
    private readonly TextStyle _heading = new(Font.DefaultBold, 40) { Kerning = false };
    private readonly Paint _ink = SceneSet.Ink;
    private readonly Paint[] _shapes = [.. scenes.Shapes.Select(shape => (Paint)shape.Colour)];
    private readonly Paint[] _stripes = [.. scenes.ClipStripes.Select(stripe => (Paint)stripe.Colour)];

    // Kept as SkiaCanvas keeps its canvas, whose clip it sets again on every draw: Reset draws this mask again.
    private readonly ClipMask _clip = ClipMask.FromPath(SceneSet.Size, SceneSet.Size, new VectorPath());

    public void Draw(DrawingScene scene)
    {
        _image.Pixels.Fill(255);
        switch (scene)
        {
            case DrawingScene.Shapes:
                for (var i = 0; i < _shapes.Length; i++)
                    ImageDrawing.Fill(_image, scenes.Shapes[i].Path.Ours, _shapes[i], scenes.Shapes[i].Path.Rule);
                break;
            case DrawingScene.Strokes:
                for (var i = 0; i < scenes.Strokes.Count; i++)
                    ImageDrawing.Stroke(_image, scenes.Strokes[i].Path.Ours, _ink, scenes.Strokes[i].Style);
                break;
            case DrawingScene.Dashes:
                for (var i = 0; i < scenes.Dashes.Count; i++)
                    ImageDrawing.Stroke(_image, scenes.Dashes[i].Path.Ours, _ink, scenes.Dashes[i].Style);
                break;
            case DrawingScene.Clip:
                _clip.Reset(scenes.ClipOuter.Ours).Intersect(scenes.ClipInner.Ours);
                for (var i = 0; i < _stripes.Length; i++)
                    ImageDrawing.Fill(_image, scenes.ClipStripes[i].Path.Ours, _stripes[i], clip: _clip);
                break;
            case DrawingScene.Gradients:
                ImageDrawing.Fill(_image, scenes.LinearPath.Ours, scenes.Linear);
                ImageDrawing.Fill(_image, scenes.RadialPath.Ours, scenes.Radial);
                break;
            case DrawingScene.Text:
                ImageDrawing.DrawText(_image, SceneSet.Heading, 24, 60, _heading, _ink);
                for (var i = 0; i < SceneSet.Lines.Length; i++)
                    ImageDrawing.DrawText(_image, SceneSet.Lines[i], 24, 120 + i * 34, _body, _ink);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scene), scene, "No such scene.");
        }
    }

    // Every scene ends opaque on its white canvas, where premultiplied and unpremultiplied pixels are the same bytes.
    public RgbaImage Snapshot() => new(SceneSet.Size, SceneSet.Size, _image.Pixels.ToArray());

    public void Dispose()
    {
        _clip.Dispose();
        _image.Dispose();
    }
}
