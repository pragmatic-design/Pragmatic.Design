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
            if (fill && _state.FillSpace.Kind != RenderColourSpaceKind.Pattern)
                ImageDrawing.Fill(target, DevicePath(_path), _state.FillColour, rule, opacity: _state.FillAlpha, clip: Clip);
            if (stroke && _state.StrokeSpace.Kind != RenderColourSpaceKind.Pattern)
                Stroke(_path);
            if (_pendingClip is { } clipRule)
                _state.Clip = new ClipChain(_state.Clip, DevicePath(_path), clipRule, target.Width, target.Height);
        }
        else if (_pendingClip is not null)
        {
            // An empty path clips everything away.
            _state.Clip = new ClipChain(_state.Clip, new VectorPath(), FillRule.NonZero, target.Width, target.Height);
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
    private void Stroke(VectorPath path)
    {
        if (_state.LineWidth <= 0)
        {
            var scale = MathF.Sqrt(MathF.Abs(_state.Ctm.GetDeterminant()));
            if (!(scale > 0) || !float.IsFinite(scale))
                return; // a matrix that flattens the page leaves the line nowhere to be
            var hairline = Style(1f, scale);
            ImageDrawing.Stroke(target, DevicePath(path), _state.StrokeColour, hairline, opacity: _state.StrokeAlpha, clip: Clip);
            return;
        }

        ImageDrawing.StrokeTransformed(target, path, _state.StrokeColour, Style(_state.LineWidth, 1f), _state.Ctm, opacity: _state.StrokeAlpha,
            clip: Clip);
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
