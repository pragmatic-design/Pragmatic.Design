using System.Buffers;
using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>
///     One output row of RGBA at a time, from the frame's planes, whole or banded, with the scratch a row needs rented once: what
///     <see cref="JpegColorConverter" /> does to a row.
/// </summary>
internal readonly struct JpegRowConverter : IDisposable
{
    private readonly JpegFrame _frame;
    private readonly byte[] _cbRow;
    private readonly byte[] _crRow;
    private readonly byte[] _kRow;
    private readonly byte[] _blend;

    public JpegRowConverter(JpegFrame frame)
    {
        _frame = frame;
        if (frame.Components.Length == 1)
        {
            _cbRow = _crRow = _kRow = _blend = [];
            return;
        }

        var y = frame.Components[0];
        if (y.HorizontalFactor != frame.MaxHorizontalFactor || y.VerticalFactor != frame.MaxVerticalFactor)
            throw new ImageDecodeException("JPEG luma is subsampled, which is not supported.");
        var pool = ArrayPool<byte>.Shared;
        _cbRow = pool.Rent(frame.OutputWidth);
        _crRow = pool.Rent(frame.OutputWidth);
        _kRow = frame.Components.Length == 4 ? pool.Rent(frame.OutputWidth) : [];
        var widest = 0;
        for (var i = 1; i < frame.Components.Length; i++)
            widest = Math.Max(widest, frame.Components[i].ScaledWidth);
        _blend = pool.Rent(widest);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void Convert(int row, Span<byte> rgba)
    {
        var width = _frame.OutputWidth;
        var y = _frame.Components[0];
        var luma = y.Plane.AsSpan(y.RowOffset(row), width);
        if (_frame.Components.Length == 1)
        {
            JpegColorConverter.GrayToRgba(luma, rgba);
            return;
        }

        JpegColorConverter.UpsampledRow(_frame.Components[1], _frame, row, _cbRow.AsSpan(0, width), _blend);
        JpegColorConverter.UpsampledRow(_frame.Components[2], _frame, row, _crRow.AsSpan(0, width), _blend);
        if (_frame.Components.Length == 3)
        {
            if (_frame.Rgb)
                JpegColorConverter.RgbToRgba(luma, _cbRow.AsSpan(0, width), _crRow.AsSpan(0, width), rgba);
            else
                JpegColorConverter.YCbCrToRgba(luma, _cbRow, _crRow, rgba);
            return;
        }

        var k = _kRow.AsSpan(0, width);
        JpegColorConverter.UpsampledRow(_frame.Components[3], _frame, row, k, _blend);
        if (_frame.Ycck)
            JpegColorConverter.YcckToRgba(luma, _cbRow, _crRow, k, rgba);
        else
            JpegColorConverter.CmykToRgba(luma, _cbRow, _crRow, k, rgba);
    }

    /// <summary>
    ///     One row of a four-component frame as its inks, C, M, Y and K each 0 (none) to 255, in the four bytes of each pixel:
    ///     the samples a CMYK profile describes, before any colour is made of them.
    /// </summary>
    public void ConvertInks(int row, Span<byte> inks)
    {
        var width = _frame.OutputWidth;
        var y = _frame.Components[0];
        var first = y.Plane.AsSpan(y.RowOffset(row), width);
        JpegColorConverter.UpsampledRow(_frame.Components[1], _frame, row, _cbRow.AsSpan(0, width), _blend);
        JpegColorConverter.UpsampledRow(_frame.Components[2], _frame, row, _crRow.AsSpan(0, width), _blend);
        var k = _kRow.AsSpan(0, width);
        JpegColorConverter.UpsampledRow(_frame.Components[3], _frame, row, k, _blend);
        if (_frame.Ycck)
            JpegColorConverter.YcckToInks(first, _cbRow, _crRow, k, inks);
        else
            JpegColorConverter.CmykToInks(first, _cbRow, _crRow, k, inks);
    }

    public void Dispose()
    {
        // A default instance, never constructed, holds nothing.
        if (_frame is null || _frame.Components.Length == 1)
            return;
        var pool = ArrayPool<byte>.Shared;
        pool.Return(_cbRow);
        pool.Return(_crRow);
        if (_frame.Components.Length == 4)
            pool.Return(_kRow);
        pool.Return(_blend);
    }
}
