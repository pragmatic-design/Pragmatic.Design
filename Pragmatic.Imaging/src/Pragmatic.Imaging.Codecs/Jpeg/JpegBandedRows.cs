using System.Buffers;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>
///     Converts a banded frame's rows as its scan goes and hands them to a sink: the rows of a band once the next band is decoded,
///     since the triangle filter of a band's last row reads the first chroma row of the next, and the last band's rows when the
///     scan ends (<see cref="Finish" />).
/// </summary>
internal struct JpegBandedRows(IRowSink sink) : IJpegBandListener, IDisposable
{
    private JpegFrame? _frame;
    private JpegRowConverter _converter;
    private byte[]? _rgba;
    private int _converted;

    public readonly bool Bands => true;

    /// <summary>Whether the frame was banded, so the rows have gone (or are going) to the sink from here.</summary>
    public readonly bool Began => _frame is not null;

    public void Begin(JpegFrame frame)
    {
        _converter = new JpegRowConverter(frame);
        _rgba = ArrayPool<byte>.Shared.Rent(frame.OutputWidth * 4);
        _frame = frame;
    }

    public void Decoded(int band) => ConvertUpTo(Math.Min(band * _frame!.BandHeight, _frame.OutputHeight));

    /// <summary>The scan is over: the rows left, those of the last band.</summary>
    public void Finish() => ConvertUpTo(_frame!.OutputHeight);

    private void ConvertUpTo(int end)
    {
        var row = _rgba.AsSpan(0, _frame!.OutputWidth * 4);
        for (; _converted < end; _converted++)
        {
            _converter.Convert(_converted, row);
            sink.Accept(row);
        }
    }

    public void Dispose()
    {
        _converter.Dispose();
        if (_rgba is not null)
            ArrayPool<byte>.Shared.Return(_rgba);
        _rgba = null;
    }
}
