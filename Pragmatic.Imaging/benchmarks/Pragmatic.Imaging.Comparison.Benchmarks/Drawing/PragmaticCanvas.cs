using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Drawing;

/// <summary>The scenes drawn by <see cref="ImageDrawing" /> on a <see cref="PixelBuffer" />.</summary>
internal sealed class PragmaticCanvas(SceneSet scenes) : IDrawingCanvas
{
    private readonly PixelBuffer _image = new(SceneSet.Size, SceneSet.Size);
    private readonly TextStyle _body = new(Font.Default, 22) { Kerning = false };
    private readonly TextStyle _heading = new(Font.DefaultBold, 40) { Kerning = false };

    public void Draw(DrawingScene scene)
    {
        _image.Pixels.Fill(255);
        switch (scene)
        {
            case DrawingScene.Shapes:
                foreach (var (path, colour) in scenes.Shapes)
                    ImageDrawing.Fill(_image, path.Ours, colour, path.Rule);
                break;
            case DrawingScene.Strokes:
                foreach (var (path, style) in scenes.Strokes)
                    ImageDrawing.Stroke(_image, path.Ours, SceneSet.Ink, style);
                break;
            case DrawingScene.Dashes:
                foreach (var (path, style) in scenes.Dashes)
                    ImageDrawing.Stroke(_image, path.Ours, SceneSet.Ink, style);
                break;
            case DrawingScene.Clip:
                using (var clip = ClipMask.FromPath(SceneSet.Size, SceneSet.Size, scenes.ClipOuter.Ours).Intersect(scenes.ClipInner.Ours))
                {
                    foreach (var (path, colour) in scenes.ClipStripes)
                        ImageDrawing.Fill(_image, path.Ours, colour, clip: clip);
                }

                break;
            case DrawingScene.Gradients:
                ImageDrawing.Fill(_image, scenes.LinearPath.Ours, scenes.Linear);
                ImageDrawing.Fill(_image, scenes.RadialPath.Ours, scenes.Radial);
                break;
            case DrawingScene.Text:
                ImageDrawing.DrawText(_image, SceneSet.Heading, 24, 60, _heading, SceneSet.Ink);
                for (var i = 0; i < SceneSet.Lines.Length; i++)
                    ImageDrawing.DrawText(_image, SceneSet.Lines[i], 24, 120 + i * 34, _body, SceneSet.Ink);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scene), scene, "No such scene.");
        }
    }

    // Every scene ends opaque on its white canvas, where premultiplied and unpremultiplied pixels are the same bytes.
    public RgbaImage Snapshot() => new(SceneSet.Size, SceneSet.Size, _image.Pixels.ToArray());

    public void Dispose() => _image.Dispose();
}
