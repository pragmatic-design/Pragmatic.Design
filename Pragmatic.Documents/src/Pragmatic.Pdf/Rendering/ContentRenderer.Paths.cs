using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Pdf.Rendering;

internal sealed partial class ContentRenderer
{
    private VectorPath _path = new();
    private Vector2 _current;
    private Vector2 _start;
    private FillRule? _pendingClip;

    /// <summary>Path construction (§8.5.2), painting (§8.5.3) and clipping (§8.5.4); false for any other operator.</summary>
    private bool PathOperator(ReadOnlySpan<byte> op)
    {
        switch (op)
        {
            case [(byte)'m'] when Floats(2):
                _path.MoveTo(_numbers[0], _numbers[1]);
                _current = _start = new Vector2(_numbers[0], _numbers[1]);
                return true;
            case [(byte)'l'] when Floats(2):
                _path.LineTo(_numbers[0], _numbers[1]);
                _current = new Vector2(_numbers[0], _numbers[1]);
                return true;
            case [(byte)'c'] when Floats(6):
                _path.CubicTo(_numbers[0], _numbers[1], _numbers[2], _numbers[3], _numbers[4], _numbers[5]);
                _current = new Vector2(_numbers[4], _numbers[5]);
                return true;
            case [(byte)'v'] when Floats(4):
                _path.CubicTo(_current.X, _current.Y, _numbers[0], _numbers[1], _numbers[2], _numbers[3]);
                _current = new Vector2(_numbers[2], _numbers[3]);
                return true;
            case [(byte)'y'] when Floats(4):
                _path.CubicTo(_numbers[0], _numbers[1], _numbers[2], _numbers[3], _numbers[2], _numbers[3]);
                _current = new Vector2(_numbers[2], _numbers[3]);
                return true;
            case [(byte)'h']:
                _path.Close();
                _current = _start;
                return true;
            case [(byte)'r', (byte)'e'] when Floats(4):
                _path.AddRectangle(_numbers[0], _numbers[1], _numbers[2], _numbers[3]);
                _current = _start = new Vector2(_numbers[0], _numbers[1]);
                return true;
            case [(byte)'W']:
                _pendingClip = FillRule.NonZero;
                return true;
            case [(byte)'W', (byte)'*']:
                _pendingClip = FillRule.EvenOdd;
                return true;
            case [(byte)'f'] or [(byte)'F']:
                Paint(FillRule.NonZero, fill: true, stroke: false);
                return true;
            case [(byte)'f', (byte)'*']:
                Paint(FillRule.EvenOdd, fill: true, stroke: false);
                return true;
            case [(byte)'S']:
                Paint(FillRule.NonZero, fill: false, stroke: true);
                return true;
            case [(byte)'s']:
                _path.Close();
                Paint(FillRule.NonZero, fill: false, stroke: true);
                return true;
            case [(byte)'B']:
                Paint(FillRule.NonZero, fill: true, stroke: true);
                return true;
            case [(byte)'B', (byte)'*']:
                Paint(FillRule.EvenOdd, fill: true, stroke: true);
                return true;
            case [(byte)'b']:
                _path.Close();
                Paint(FillRule.NonZero, fill: true, stroke: true);
                return true;
            case [(byte)'b', (byte)'*']:
                _path.Close();
                Paint(FillRule.EvenOdd, fill: true, stroke: true);
                return true;
            case [(byte)'n']:
                Paint(FillRule.NonZero, fill: false, stroke: false);
                return true;
            default:
                return false;
        }
    }

    // Fill, then stroke, then the clip a W before the painting operator asked for (§8.5.4: it takes effect after the paint),
    // then a new path.
    private void Paint(FillRule rule, bool fill, bool stroke)
    {
        if (!_path.IsEmpty)
        {
            if (fill)
                Fill(DevicePath(_path), rule);
            if (stroke)
                Stroke(_path);
            if (_pendingClip is { } clipRule)
                _state.Clip = new ClipChain(_state.Clip, DevicePath(_path), clipRule, _target.Width, _target.Height);
        }
        else if (_pendingClip is not null)
        {
            // An empty path clips everything away.
            _state.Clip = new ClipChain(_state.Clip, new VectorPath(), FillRule.NonZero, _target.Width, _target.Height);
        }

        _pendingClip = null;
        _path = new VectorPath();
    }

    private VectorPath DevicePath(VectorPath path)
    {
        var device = new VectorPath();
        device.Append(path, _state.Ctm);
        return device;
    }

    // A width of zero is the thinnest line the device can draw (§8.4.3.2): one pixel, its dashes scaled with the page.
    // Any other width is in user space and drawn through the matrix, so a skew or an uneven scale shapes the band.
    private void Fill(VectorPath device, FillRule rule)
    {
        if (Hidden)
            return;
        var area = Area(device, 1f);
        if (PaintOf(fill: true, area) is not { } paint)
            return;
        var canvas = Canvas();
        ImageDrawing.Fill(canvas, device, paint, rule, opacity: _state.FillAlpha, clip: Clip);
        Composite(canvas, area);
    }

    private void Stroke(VectorPath path)
    {
        if (Hidden)
            return;
        if (_state.LineWidth <= 0)
        {
            var scale = MathF.Sqrt(MathF.Abs(_state.Ctm.GetDeterminant()));
            if (!(scale > 0) || !float.IsFinite(scale))
                return; // a matrix that flattens the page leaves the line nowhere to be
            var device = DevicePath(path);
            var hairlineArea = Area(device, 2f);
            if (PaintOf(fill: false, hairlineArea) is not { } hairlinePaint)
                return;
            var hairlineCanvas = Canvas();
            ImageDrawing.Stroke(hairlineCanvas, device, hairlinePaint, Style(1f, scale), opacity: _state.StrokeAlpha, clip: Clip);
            Composite(hairlineCanvas, hairlineArea);
            return;
        }

        // The band reaches at most half the width, times the miter limit at a sharp join, from the path, in user space.
        var m = _state.Ctm;
        var stretch = MathF.Max(new Vector2(m.M11, m.M12).Length(), new Vector2(m.M21, m.M22).Length());
        var reach = _state.LineWidth * stretch * MathF.Max(_state.MiterLimit, 1.5f) / 2 + 2;
        var area = Area(DevicePath(path), reach);
        if (PaintOf(fill: false, area) is not { } paint)
            return;
        var canvas = Canvas();
        ImageDrawing.StrokeTransformed(canvas, path, paint, Style(_state.LineWidth, 1f), _state.Ctm, opacity: _state.StrokeAlpha, clip: Clip);
        Composite(canvas, area);
    }

    private StrokeStyle Style(float width, float dashScale)
    {
        var dashes = _state.Dashes;
        if (dashScale != 1f && dashes.Length > 0)
            dashes = [.. dashes.Select(d => d * dashScale)];
        return new StrokeStyle(width)
        {
            Cap = _state.Cap,
            Join = _state.Join,
            MiterLimit = _state.MiterLimit,
            Dashes = dashes,
            DashOffset = _state.DashPhase * dashScale,
        };
    }
}
