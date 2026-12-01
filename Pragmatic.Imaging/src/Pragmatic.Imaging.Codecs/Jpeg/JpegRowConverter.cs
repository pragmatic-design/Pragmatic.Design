using System.Buffers;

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
    private readonly byte[] _blend;

    public JpegRowConverter(JpegFrame frame)
    {
        _frame = frame;
        if (frame.Components.Length == 1)
        {
            _cbRow = _crRow = _blend = [];
            return;
        }

        var y = frame.Components[0];
        if (y.HorizontalFactor != frame.MaxHorizontalFactor || y.VerticalFactor != frame.MaxVerticalFactor)
            throw new ImageDecodeException("JPEG luma is subsampled, which is not supported.");
        var pool = ArrayPool<byte>.Shared;
        _cbRow = pool.Rent(frame.OutputWidth);
        _crRow = pool.Rent(frame.OutputWidth);
        _blend = pool.Rent(Math.Max(frame.Components[1].ScaledWidth, frame.Components[2].ScaledWidth));
    }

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
        JpegColorConverter.YCbCrToRgba(luma, _cbRow, _crRow, rgba);
    }

    public void Dispose()
    {
        // A default instance, never constructed, holds nothing.
        if (_frame is null || _frame.Components.Length == 1)
            return;
        var pool = ArrayPool<byte>.Shared;
        pool.Return(_cbRow);
        pool.Return(_crRow);
        pool.Return(_blend);
    }
}
