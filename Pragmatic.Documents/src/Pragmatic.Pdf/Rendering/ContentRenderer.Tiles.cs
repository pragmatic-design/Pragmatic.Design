using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Rendering.Patterns;

namespace Pragmatic.Pdf.Rendering;

internal sealed partial class ContentRenderer
{
    // The most copies of a cell drawn into one tile along each axis: a box many steps wide is cut there.
    private const int MaxCopiesPerAxis = 8;

    /// <summary>
    ///     A tiling pattern as a repeating image: one period of it, <c>XStep</c> by <c>YStep</c> of pattern space from the
    ///     corner of the box, drawn at about the device's resolution. Every copy of the cell whose box reaches that period is
    ///     drawn into it, each clipped to its box, so a cell larger than its step overlaps its neighbours as it should.
    /// </summary>
    private ImagePattern? TilePaint(TilingPattern pattern)
    {
        if (_lastTile is { } last && ReferenceEquals(last.Pattern, pattern))
            return last.Paint;
        if (_cells.Count >= MaxFormDepth || !_cells.Add(pattern.Cell))
            return null;
        try
        {
            var paint = DrawTile(pattern);
            _lastTile = paint is null ? null : (pattern, paint);
            return paint;
        }
        finally
        {
            _cells.Remove(pattern.Cell);
        }
    }

    private ImagePattern? DrawTile(TilingPattern pattern)
    {
        var m = pattern.ToDevice;
        var width = TileSide(MathF.Abs(pattern.XStep) * new Vector2(m.M11, m.M12).Length());
        var height = TileSide(MathF.Abs(pattern.YStep) * new Vector2(m.M21, m.M22).Length());
        if (width == 0 || height == 0)
            return null;
        if ((long)width * height > MaxTilePixels)
        {
            var shrink = MathF.Sqrt((float)MaxTilePixels / ((long)width * height));
            (width, height) = (Math.Max(1, (int)(width * shrink)), Math.Max(1, (int)(height * shrink)));
        }

        // Tile pixel (px, py) is pattern space (box left + px·XStep/width, box bottom + py·YStep/height).
        var box = pattern.Box;
        var tileToPattern = new Matrix3x2(pattern.XStep / width, 0, 0, pattern.YStep / height, box.X, box.Y);
        if (!Matrix3x2.Invert(tileToPattern, out var patternToTile))
            return null;
        var toDevice = tileToPattern * pattern.ToDevice;
        var determinant = toDevice.GetDeterminant();
        if (!float.IsFinite(determinant) || determinant == 0)
            return null;

        using var tile = new PixelBuffer(width, height);
        tile.Pixels.Clear();
        var cell = new ContentRenderer(reader, tile) { _cells = _cells, _interpreted = _interpreted, _cellColour = pattern.Colour };
        var content = pattern.Cell.Decode();
        var resources = reader.Get<PdfDictionary>(pattern.Cell, "Resources");
        var (across, up) = (Copies(box.X, box.Z, pattern.XStep), Copies(box.Y, box.W, pattern.YStep));
        try
        {
            for (var j = up.First; j <= up.Last; j++)
            {
                for (var i = across.First; i <= across.Last; i++)
                    cell.RenderCopy(content, resources, Matrix3x2.CreateTranslation(i * pattern.XStep, j * pattern.YStep) * patternToTile, box);
            }
        }
        finally
        {
            _interpreted = cell._interpreted;
            cell.ReleaseScratch();
        }

        return new ImagePattern(tile, toDevice);
    }

    // The copies k of the cell, along one axis, whose box [low + k·step, high + k·step] reaches the tile's period, which
    // runs one step from low (down from it, for a negative step).
    private static (int First, int Last) Copies(float low, float high, float step)
    {
        var size = MathF.Abs(step);
        var start = step > 0 ? low : low + step;
        var reach = (int)Math.Min(MathF.Ceiling((high - low) / size) + 1, MaxCopiesPerAxis);
        var (first, last) = (int.MaxValue, int.MinValue);
        for (var k = -reach; k <= reach; k++)
        {
            if (low + k * step < start + size && high + k * step > start)
                (first, last) = (Math.Min(first, k), Math.Max(last, k));
        }

        return first <= last ? (first, last) : (0, -1);
    }

    private static int TileSide(float pixels) => float.IsFinite(pixels) && pixels > 0 ? (int)Math.Clamp(MathF.Ceiling(pixels), 1, MaxTileSide) : 0;

    // One copy of the cell, in a fresh graphics state whose colour is the pattern's when it is uncoloured, clipped to its box.
    private void RenderCopy(ReadOnlyMemory<byte> content, PdfDictionary? resources, Matrix3x2 ctm, Vector4 box)
    {
        _state = new RenderState { Ctm = ctm };
        if (_cellColour is { } colour)
            (_state.FillSpace, _state.FillColour, _state.StrokeSpace, _state.StrokeColour) = (RenderColourSpace.DeviceRgb, colour, RenderColourSpace.DeviceRgb, colour);
        _baseCtm = ctm;
        var bounds = new VectorPath().AddRectangle(box.X, box.Y, box.Z - box.X, box.W - box.Y);
        _state.Clip = new ClipChain(null, DevicePath(bounds), FillRule.NonZero, _target.Width, _target.Height);
        try
        {
            Run(content, resources, 0);
        }
        finally
        {
            ClipChain.ReleaseUpTo(_state.Clip, null);
        }
    }
}
