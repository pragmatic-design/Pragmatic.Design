using System.Buffers;
using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The stripes of one loop restoration unit, each in the window the decoder filters it from
///     (<see cref="Av1RestorationPlane.FillWindow" />), stacked one after another: the search reads a unit many times, once
///     per candidate filter, and builds its windows once.
/// </summary>
internal sealed class Av1RestorationWindows
{
    private const int Border = Av1RestorationPlane.Border;
    private const int MostStripes = 16;

    private readonly int[] _top = new int[MostStripes];
    private readonly int[] _rows = new int[MostStripes];
    private readonly int[] _start = new int[MostStripes];
    private byte[] _samples = [];

    /// <summary>The unit's first column in the plane.</summary>
    public int Left { get; private set; }

    /// <summary>The unit's columns.</summary>
    public int Width { get; private set; }

    /// <summary>The row length of every window: the unit's columns and 3 of context on each side.</summary>
    public int Stride => Width + (2 * Border);

    /// <summary>The unit's stripes.</summary>
    public int Count { get; private set; }

    /// <summary>The unit's samples: every row of every stripe.</summary>
    public int Samples { get; private set; }

    /// <summary>The plane row stripe <paramref name="stripe" /> starts at.</summary>
    public int Top(int stripe) => _top[stripe];

    /// <summary>The rows of stripe <paramref name="stripe" />.</summary>
    public int Rows(int stripe) => _rows[stripe];

    /// <summary>The window of stripe <paramref name="stripe" />: its rows and 3 of context above and below.</summary>
    public ReadOnlySpan<byte> Window(int stripe) =>
        _samples.AsSpan(_start[stripe], Stride * (_rows[stripe] + (2 * Border)));

    /// <summary>The sample at <paramref name="row" /> and <paramref name="column" /> of a stripe, inside the unit.</summary>
    public byte At(int stripe, int row, int column) =>
        _samples[_start[stripe] + ((row + Border) * Stride) + column + Border];

    /// <summary>The windows of the unit that covers <paramref name="width" /> columns from <paramref name="left" />, rows <paramref name="top" /> to <paramref name="bottom" />.</summary>
    public void Load(in Av1RestorationPlane plane, int left, int width, int top, int bottom)
    {
        Left = left;
        Width = width;
        Count = 0;
        Samples = 0;
        var length = 0;
        for (var y = top; y < bottom; Count++)
        {
            var rows = plane.StripeAt(y, bottom, out _);
            _top[Count] = y;
            _rows[Count] = rows;
            _start[Count] = length;
            length += Stride * (rows + (2 * Border));
            Samples += width * rows;
            y += rows;
        }

        if (_samples.Length < length)
        {
            Release();
            _samples = ArrayPool<byte>.Shared.Rent(length);
        }

        for (var stripe = 0; stripe < Count; stripe++)
        {
            plane.StripeAt(_top[stripe], bottom, out var nominal);
            var window = _samples.AsSpan(_start[stripe], Stride * (_rows[stripe] + (2 * Border)));
            plane.FillWindow(window, Stride, left, _top[stripe], _rows[stripe], nominal);
        }
    }

    /// <summary>
    ///     Takes from the pool, on the calling thread, room for the windows of any unit up to <paramref name="width" />
    ///     columns and <paramref name="height" /> rows: each stripe adds its context rows, and a unit has at most
    ///     <see cref="MostStripes" />.
    /// </summary>
    public void Reserve(int width, int height)
    {
        var length = (width + (2 * Border)) * (height + (2 * Border * MostStripes));
        if (_samples.Length >= length)
            return;
        Release();
        _samples = ArrayPool<byte>.Shared.Rent(length);
    }

    /// <summary>Gives the windows back to the pool.</summary>
    public void Release()
    {
        if (_samples.Length > 0)
            ArrayPool<byte>.Shared.Return(_samples);
        _samples = [];
    }
}
