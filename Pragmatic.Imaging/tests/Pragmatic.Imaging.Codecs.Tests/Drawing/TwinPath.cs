using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using SkiaSharp;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>One path built twice, as a <see cref="VectorPath" /> and with Skia's <see cref="SKPathBuilder" />, from the same calls.</summary>
internal sealed class TwinPath : IDisposable
{
    private SKPathBuilder _skia = new();

    public VectorPath Ours { get; } = new();

    /// <summary>Skia's path as built so far, filled by <paramref name="rule" />.</summary>
    public SKPath Skia(FillRule rule)
    {
        _skia.FillType = rule == FillRule.EvenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding;
        return _skia.Snapshot();
    }

    public TwinPath MoveTo(float x, float y)
    {
        Ours.MoveTo(x, y);
        _skia.MoveTo(x, y);
        return this;
    }

    public TwinPath LineTo(float x, float y)
    {
        Ours.LineTo(x, y);
        _skia.LineTo(x, y);
        return this;
    }

    public TwinPath QuadraticTo(float cx, float cy, float x, float y)
    {
        Ours.QuadraticTo(cx, cy, x, y);
        _skia.QuadTo(cx, cy, x, y);
        return this;
    }

    public TwinPath CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
    {
        Ours.CubicTo(c1x, c1y, c2x, c2y, x, y);
        _skia.CubicTo(c1x, c1y, c2x, c2y, x, y);
        return this;
    }

    public TwinPath ArcTo(float rx, float ry, float rotation, bool largeArc, bool sweep, float x, float y)
    {
        Ours.ArcTo(rx, ry, rotation, largeArc, sweep, x, y);
        // SVG's sweep flag of 1 turns the way the y-down screen calls clockwise, as Skia's own SVG parser maps it.
        _skia.ArcTo(rx, ry, rotation, largeArc ? SKPathArcSize.Large : SKPathArcSize.Small,
            sweep ? SKPathDirection.Clockwise : SKPathDirection.CounterClockwise, x, y);
        return this;
    }

    public TwinPath Close()
    {
        Ours.Close();
        _skia.Close();
        return this;
    }

    public TwinPath Rectangle(float x, float y, float width, float height)
    {
        Ours.AddRectangle(x, y, width, height);
        _skia.AddRect(SKRect.Create(x, y, width, height), SKPathDirection.Clockwise);
        return this;
    }

    public TwinPath Ellipse(float cx, float cy, float rx, float ry)
    {
        Ours.AddEllipse(cx, cy, rx, ry);
        _skia.AddOval(new SKRect(cx - rx, cy - ry, cx + rx, cy + ry), SKPathDirection.Clockwise);
        return this;
    }

    /// <summary>Maps what is built so far, as <see cref="VectorPath.Transform" /> does.</summary>
    public TwinPath Transform(Matrix3x2 matrix)
    {
        Ours.Transform(matrix);
        using var built = _skia.Snapshot();
        var skiaMatrix = new SKMatrix(matrix.M11, matrix.M21, matrix.M31, matrix.M12, matrix.M22, matrix.M32, 0, 0, 1);
        var transformed = new SKPathBuilder();
        transformed.AddPath(built, in skiaMatrix, SKPathAddMode.Append);
        _skia.Dispose();
        _skia = transformed;
        return this;
    }

    public void Dispose() => _skia.Dispose();
}
