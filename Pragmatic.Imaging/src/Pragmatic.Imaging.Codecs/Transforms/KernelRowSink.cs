using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     The kernel resize, fed a row at a time: each source row is widened to floats into a window that slides down the image, and every
///     destination row whose last source row has arrived is computed at once, vertical pass then horizontal, and narrowed into the
///     destination. A destination row waiting for a source row needs only the last <c>TapsPerIndex</c> rows, the window's height, so a
///     row overwritten in the window is never one still to be read. <see cref="Resampler" /> resizes a whole image through this too.
/// </summary>
/// <remarks>
///     A struct so that <see cref="Resampler" />, which calls it directly, allocates nothing for it: a whole-image resize allocated no
///     object before the stage was split out, and its allocation is pinned. It mutates itself, so it lives in one place: a local the
///     resampler does not copy, or a single box that <see cref="StreamingResize" /> keeps as both its sink and its stage.
/// </remarks>
internal struct KernelRowSink : IRowSink, IDisposable
{
    private readonly PixelFormat _format;
    private readonly bool _translucent;
    private readonly float _scale;
    private readonly ResampleWeights _horizontal;
    private readonly ResampleWeights _vertical;
    private readonly PixelBuffer? _destination;
    private readonly IRowSink? _output;
    private readonly int _height;
    private readonly int _rowBytes;
    private readonly int _sourceRowFloats;
    private readonly int _destinationRowFloats;
    private readonly int _windowRows;
    private readonly float[] _window;
    private readonly float[] _accumulator;
    private readonly float[] _resampled;
    private readonly byte[]? _narrowed;
    private int _row;
    private int _next;

    /// <summary>
    ///     The resized rows into <paramref name="destination" />. <paramref name="geometry" /> places the rows read on the original source,
    ///     each axis: <see cref="AxisGeometry.Of" /> their size when they are the source itself.
    /// </summary>
    public KernelRowSink(int sourceWidth, int sourceHeight, (AxisGeometry Horizontal, AxisGeometry Vertical) geometry, PixelFormat format, bool translucent,
        ResizeFilter filter, PixelBuffer destination)
        : this(sourceWidth, sourceHeight, geometry, format, translucent, filter, destination.Width, destination.Height, destination, null)
    {
    }

    /// <summary>
    ///     The resized rows, <paramref name="width" /> × <paramref name="height" />, handed to <paramref name="output" /> one at a time as
    ///     each is computed: the same bytes, narrowed into one row that is reused.
    /// </summary>
    public KernelRowSink(int sourceWidth, int sourceHeight, (AxisGeometry Horizontal, AxisGeometry Vertical) geometry, PixelFormat format, bool translucent,
        ResizeFilter filter, int width, int height, IRowSink output)
        : this(sourceWidth, sourceHeight, geometry, format, translucent, filter, width, height, null, output)
    {
    }

    private KernelRowSink(int sourceWidth, int sourceHeight, (AxisGeometry Horizontal, AxisGeometry Vertical) geometry, PixelFormat format, bool translucent,
        ResizeFilter filter, int width, int height, PixelBuffer? destination, IRowSink? output)
    {
        var kernel = ResampleKernel.For(filter);
        _format = format;
        _translucent = translucent;
        _scale = PixelRows.Scale(format);
        _horizontal = ResampleWeights.Compute(sourceWidth, width, kernel, geometry.Horizontal);
        _vertical = ResampleWeights.Compute(sourceHeight, height, kernel, geometry.Vertical);
        _destination = destination;
        _output = output;
        _height = height;
        _sourceRowFloats = sourceWidth * 4;
        _destinationRowFloats = width * 4;
        _windowRows = _vertical.TapsPerIndex;

        var pool = ArrayPool<float>.Shared;
        _window = pool.Rent(_windowRows * _sourceRowFloats);
        _accumulator = pool.Rent(_sourceRowFloats);
        _resampled = pool.Rent(_destinationRowFloats);
        _rowBytes = width * format.BytesPerPixel();
        _narrowed = output is null ? null : ArrayPool<byte>.Shared.Rent(_rowBytes);
    }

    public void Accept(Span<byte> row)
    {
        var index = _row++;
        var floats = _window.AsSpan(index % _windowRows * _sourceRowFloats, _sourceRowFloats);
        PixelRows.Widen(_format, row, floats);
        if (_translucent)
            PixelRows.Premultiply(floats, _scale);

        while (_next < _height && _vertical.Starts[_next] + _vertical.Counts[_next] - 1 <= index)
            Emit(_next++);
    }

    private void Emit(int y)
    {
        var accumulator = _accumulator.AsSpan(0, _sourceRowFloats);
        var resampled = _resampled.AsSpan(0, _destinationRowFloats);
        VerticalPass(_window, _windowRows, _sourceRowFloats, _vertical, y, accumulator);
        HorizontalPass(accumulator, _horizontal, resampled);
        if (_translucent)
            PixelRows.Unpremultiply(resampled, _scale);
        if (_output is null)
        {
            PixelRows.Narrow(_format, resampled, _destination!.Row(y));
            return;
        }

        var row = _narrowed.AsSpan(0, _rowBytes);
        PixelRows.Narrow(_format, resampled, row);
        _output.Accept(row);
    }

    /// <summary>Destination row <paramref name="y" /> at source width: the weighted sum of the source rows in the window.</summary>
    private static void VerticalPass(float[] window, int windowRows, int rowFloats, ResampleWeights weights, int y, Span<float> output)
    {
        var start = weights.Starts[y];
        var count = weights.Counts[y];
        var w = weights.Weights.AsSpan(y * weights.TapsPerIndex, count);
        var acc = MemoryMarshal.Cast<float, Vector<float>>(output);
        var vectorFloats = acc.Length * Vector<float>.Count;

        var first = window.AsSpan(start % windowRows * rowFloats, rowFloats);
        var firstVectors = MemoryMarshal.Cast<float, Vector<float>>(first);
        var weight0 = new Vector<float>(w[0]);
        for (var v = 0; v < acc.Length; v++)
            acc[v] = firstVectors[v] * weight0;
        for (var i = vectorFloats; i < rowFloats; i++)
            output[i] = first[i] * w[0];

        for (var t = 1; t < count; t++)
        {
            var row = window.AsSpan((start + t) % windowRows * rowFloats, rowFloats);
            var rowVectors = MemoryMarshal.Cast<float, Vector<float>>(row);
            var weight = new Vector<float>(w[t]);
            for (var v = 0; v < acc.Length; v++)
                acc[v] += rowVectors[v] * weight;
            for (var i = vectorFloats; i < rowFloats; i++)
                output[i] += row[i] * w[t];
        }
    }

    /// <summary>One row at source width into one at destination width: for each destination pixel, a weighted sum of source pixels.</summary>
    private static void HorizontalPass(ReadOnlySpan<float> sourceRow, ResampleWeights weights, Span<float> output)
    {
        var source = MemoryMarshal.Cast<float, Vector128<float>>(sourceRow);
        var result = MemoryMarshal.Cast<float, Vector128<float>>(output);
        var taps = weights.TapsPerIndex;
        var allWeights = weights.Weights;
        for (var d = 0; d < result.Length; d++)
        {
            var start = weights.Starts[d];
            var count = weights.Counts[d];
            var w = allWeights.AsSpan(d * taps, count);
            var sum = Vector128<float>.Zero;
            for (var t = 0; t < count; t++)
                sum += source[start + t] * Vector128.Create(w[t]);
            result[d] = sum;
        }
    }

    public void Dispose()
    {
        var pool = ArrayPool<float>.Shared;
        pool.Return(_window);
        pool.Return(_accumulator);
        pool.Return(_resampled);
        if (_narrowed is not null)
            ArrayPool<byte>.Shared.Return(_narrowed);
    }
}
