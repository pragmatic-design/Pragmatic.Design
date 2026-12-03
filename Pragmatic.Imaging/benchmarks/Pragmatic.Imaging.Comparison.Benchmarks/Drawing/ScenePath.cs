using Pragmatic.Imaging.Codecs.Drawing;
using SkiaSharp;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Drawing;

/// <summary>One path built twice from the same calls: as a <see cref="VectorPath" /> and as Skia's <see cref="SKPath" />.</summary>
internal sealed class ScenePath : IDisposable
{
    private readonly SKPathBuilder _builder = new();
    private SKPath? _skia;

    public VectorPath Ours { get; } = new();

    /// <summary>Skia's path, once <see cref="Finish" /> has fixed its fill rule.</summary>
    public SKPath Skia => _skia ?? throw new InvalidOperationException("The path is not finished.");

    public FillRule Rule { get; private set; }

    public ScenePath MoveTo(float x, float y)
    {
        Ours.MoveTo(x, y);
        _builder.MoveTo(x, y);
        return this;
    }

    public ScenePath LineTo(float x, float y)
    {
        Ours.LineTo(x, y);
        _builder.LineTo(x, y);
        return this;
    }

    public ScenePath CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
    {
        Ours.CubicTo(c1x, c1y, c2x, c2y, x, y);
        _builder.CubicTo(c1x, c1y, c2x, c2y, x, y);
        return this;
    }

    public ScenePath ArcTo(float rx, float ry, float rotation, bool largeArc, bool sweep, float x, float y)
    {
        Ours.ArcTo(rx, ry, rotation, largeArc, sweep, x, y);
        // SVG's sweep flag of 1 turns the way the y-down screen calls clockwise, as Skia's own SVG parser maps it.
        _builder.ArcTo(rx, ry, rotation, largeArc ? SKPathArcSize.Large : SKPathArcSize.Small,
            sweep ? SKPathDirection.Clockwise : SKPathDirection.CounterClockwise, x, y);
        return this;
    }

    public ScenePath Close()
    {
        Ours.Close();
        _builder.Close();
        return this;
    }

    public ScenePath Rectangle(float x, float y, float width, float height)
    {
        Ours.AddRectangle(x, y, width, height);
        _builder.AddRect(SKRect.Create(x, y, width, height), SKPathDirection.Clockwise);
        return this;
    }

    public ScenePath Ellipse(float cx, float cy, float rx, float ry)
    {
        Ours.AddEllipse(cx, cy, rx, ry);
        _builder.AddOval(new SKRect(cx - rx, cy - ry, cx + rx, cy + ry), SKPathDirection.Clockwise);
        return this;
    }

    /// <summary>A star of <paramref name="points" /> points, its tips <paramref name="outer" /> from the centre and its notches <paramref name="inner" />.</summary>
    public ScenePath Star(float cx, float cy, int points, float outer, float inner)
    {
        for (var i = 0; i < points * 2; i++)
        {
            var radius = i % 2 == 0 ? outer : inner;
            var angle = MathF.PI * i / points - MathF.PI / 2;
            var (x, y) = (cx + radius * MathF.Cos(angle), cy + radius * MathF.Sin(angle));
            if (i == 0)
                MoveTo(x, y);
            else
                LineTo(x, y);
        }

        return Close();
    }

    public ScenePath Finish(FillRule rule = FillRule.NonZero)
    {
        Rule = rule;
        _builder.FillType = rule == FillRule.EvenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding;
        _skia = _builder.Snapshot();
        return this;
    }

    public void Dispose()
    {
        _skia?.Dispose();
        _builder.Dispose();
    }
}
