using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Drawing;

/// <summary>
///     The scenes drawn by SkiaSharp on its raster canvas, anti-aliased, the text unhinted at sub-pixel positions as
///     <see cref="ImageDrawing.DrawText" /> sets it. The paints, shaders and fonts are made once, as an application drawing
///     the same scene again would keep them.
/// </summary>
internal sealed class SkiaCanvas : IDrawingCanvas
{
    private readonly SceneSet _scenes;
    private readonly SKBitmap _bitmap = new(new SKImageInfo(SceneSet.Size, SceneSet.Size, SKColorType.Rgba8888, SKAlphaType.Premul));
    private readonly SKCanvas _canvas;
    private readonly SKPaint _fill = new() { IsAntialias = true, Style = SKPaintStyle.Fill };
    private readonly SKPaint[] _strokes;
    private readonly SKPaint[] _dashes;
    private readonly SKPathEffect[] _dashEffects;
    private readonly SKShader _linear;
    private readonly SKShader _radial;
    private readonly SKTypeface _regular;
    private readonly SKTypeface _bold;
    private readonly SKFont _body;
    private readonly SKFont _heading;

    public SkiaCanvas(SceneSet scenes)
    {
        _scenes = scenes;
        _canvas = new SKCanvas(_bitmap);
        _strokes = [.. scenes.Strokes.Select(stroke => Stroke(stroke.Style, null))];
        _dashEffects = [.. scenes.Dashes.Select(dash => SKPathEffect.CreateDash([.. dash.Style.Dashes], dash.Style.DashOffset))];
        _dashes = [.. scenes.Dashes.Select((dash, i) => Stroke(dash.Style, _dashEffects[i]))];
        _linear = SKShader.CreateLinearGradient(new SKPoint(scenes.Linear.Start.X, scenes.Linear.Start.Y), new SKPoint(scenes.Linear.End.X, scenes.Linear.End.Y),
            [.. scenes.Linear.Stops.Select(stop => Colour(stop.Colour))], [.. scenes.Linear.Stops.Select(stop => stop.Offset)], SKShaderTileMode.Clamp);
        _radial = SKShader.CreateRadialGradient(new SKPoint(scenes.Radial.Centre.X, scenes.Radial.Centre.Y), scenes.Radial.Radius,
            [.. scenes.Radial.Stops.Select(stop => Colour(stop.Colour))], [.. scenes.Radial.Stops.Select(stop => stop.Offset)], SKShaderTileMode.Clamp);
        _regular = SKTypeface.FromData(SKData.CreateCopy(scenes.RegularFont));
        _bold = SKTypeface.FromData(SKData.CreateCopy(scenes.BoldFont));
        _body = Font(_regular, 22);
        _heading = Font(_bold, 40);
    }

    public void Draw(DrawingScene scene)
    {
        _canvas.Clear(SKColors.White);
        switch (scene)
        {
            case DrawingScene.Shapes:
                for (var i = 0; i < _scenes.Shapes.Count; i++)
                {
                    _fill.Color = Colour(_scenes.Shapes[i].Colour);
                    _canvas.DrawPath(_scenes.Shapes[i].Path.Skia, _fill);
                }

                break;
            case DrawingScene.Strokes:
                for (var i = 0; i < _strokes.Length; i++)
                    _canvas.DrawPath(_scenes.Strokes[i].Path.Skia, _strokes[i]);
                break;
            case DrawingScene.Dashes:
                for (var i = 0; i < _dashes.Length; i++)
                    _canvas.DrawPath(_scenes.Dashes[i].Path.Skia, _dashes[i]);
                break;
            case DrawingScene.Clip:
                _canvas.Save();
                _canvas.ClipPath(_scenes.ClipOuter.Skia, SKClipOperation.Intersect, true);
                _canvas.ClipPath(_scenes.ClipInner.Skia, SKClipOperation.Intersect, true);
                for (var i = 0; i < _scenes.ClipStripes.Count; i++)
                {
                    _fill.Color = Colour(_scenes.ClipStripes[i].Colour);
                    _canvas.DrawPath(_scenes.ClipStripes[i].Path.Skia, _fill);
                }

                _canvas.Restore();
                break;
            case DrawingScene.Gradients:
                _fill.Color = SKColors.Black;
                _fill.Shader = _linear;
                _canvas.DrawPath(_scenes.LinearPath.Skia, _fill);
                _fill.Shader = _radial;
                _canvas.DrawPath(_scenes.RadialPath.Skia, _fill);
                _fill.Shader = null;
                break;
            case DrawingScene.Text:
                _fill.Color = Colour(SceneSet.Ink);
                _canvas.DrawText(SceneSet.Heading, 24, 60, SKTextAlign.Left, _heading, _fill);
                for (var i = 0; i < SceneSet.Lines.Length; i++)
                    _canvas.DrawText(SceneSet.Lines[i], 24, 120 + i * 34, SKTextAlign.Left, _body, _fill);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scene), scene, "No such scene.");
        }
    }

    // Every scene ends opaque on its white canvas, where premultiplied and unpremultiplied pixels are the same bytes.
    public RgbaImage Snapshot()
    {
        var pixels = new byte[_bitmap.ByteCount];
        Marshal.Copy(_bitmap.GetPixels(), pixels, 0, pixels.Length);
        return new RgbaImage(SceneSet.Size, SceneSet.Size, pixels);
    }

    public void Dispose()
    {
        _heading.Dispose();
        _body.Dispose();
        _bold.Dispose();
        _regular.Dispose();
        _radial.Dispose();
        _linear.Dispose();
        foreach (var paint in _dashes)
            paint.Dispose();
        foreach (var effect in _dashEffects)
            effect.Dispose();
        foreach (var paint in _strokes)
            paint.Dispose();
        _fill.Dispose();
        _canvas.Dispose();
        _bitmap.Dispose();
    }

    private static SKColor Colour(Rgba colour) => new(colour.R, colour.G, colour.B, colour.A);

    private static SKFont Font(SKTypeface typeface, float size) =>
        new(typeface, size) { Hinting = SKFontHinting.None, Subpixel = true, LinearMetrics = true, Edging = SKFontEdging.Antialias };

    private static SKPaint Stroke(StrokeStyle style, SKPathEffect? effect) => new()
    {
        IsAntialias = true,
        Style = SKPaintStyle.Stroke,
        StrokeWidth = style.Width,
        StrokeMiter = style.MiterLimit,
        StrokeJoin = style.Join switch { LineJoin.Round => SKStrokeJoin.Round, LineJoin.Bevel => SKStrokeJoin.Bevel, _ => SKStrokeJoin.Miter },
        StrokeCap = style.Cap switch { LineCap.Round => SKStrokeCap.Round, LineCap.Square => SKStrokeCap.Square, _ => SKStrokeCap.Butt },
        PathEffect = effect,
        Color = Colour(SceneSet.Ink),
    };
}
