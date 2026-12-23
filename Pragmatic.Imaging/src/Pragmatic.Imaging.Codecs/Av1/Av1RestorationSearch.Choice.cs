// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.Buffers;
using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>The search of one plane: each unit's candidates, then the frame type and each unit's choice under it.</summary>
internal sealed partial class Av1RestorationSearch
{
    private const int SgrValues = 3;

    // The bits of each unit type under each frame type, from the default CDFs: switchable, then use_wiener and
    // use_sgrproj, which code a unit restored as their second symbol.
    private static readonly double[] SwitchableBits = SymbolBits(Av1DefaultCdfTables.SwitchableRestore, 3);
    private static readonly double[] WienerFlagBits = SymbolBits(Av1DefaultCdfTables.WienerRestore, 2);
    private static readonly double[] SgrFlagBits = SymbolBits(Av1DefaultCdfTables.SgrprojRestore, 2);

    // Each unit's candidates in the plane being searched: its error unrestored, and its best filter of each kind.
    private long[] _noneError = [];
    private long[] _wienerError = [];
    private long[] _sgrError = [];
    private int[] _wienerTaps = [];
    private int[] _sgrParameters = [];

    private void Search(PlaneView view, int plane, double lambda)
    {
        var count = _cols[plane] * _rows[plane];
        RentCandidates(count);
        if (_units[plane].Length < count * Values)
        {
            if (_units[plane].Length > 0)
                ArrayPool<int>.Shared.Return(_units[plane]);
            _units[plane] = ArrayPool<int>.Shared.Rent(count * Values);
        }

        // The references a unit's filters are priced against: the last unit's, as if it had been restored by both.
        Span<int> wienerReference = stackalloc int[Av1RestorationCoder.WienerValues];
        Span<int> sgrReference = stackalloc int[Av1RestorationCoder.SelfGuidedValues];
        Av1RestorationCoder.Reset(wienerReference, sgrReference);
        var size = _sizes[plane];
        for (var row = 0; row < _rows[plane]; row++)
        {
            var (top, bottom) = view.Restoration.UnitRows(size, row, _rows[plane]);
            for (var col = 0; col < _cols[plane]; col++)
            {
                var unit = (row * _cols[plane]) + col;
                var (left, width) = view.Restoration.UnitColumns(size, col, _cols[plane]);
                _windows.Load(view.Restoration, left, width, top, bottom);
                _noneError[unit] = NoneError(view);

                _selfGuided.Search(_windows, view.Source, view.Stride, lambda, sgrReference);
                _sgrError[unit] = _selfGuided.Error;
                var sgr = _sgrParameters.AsSpan(unit * SgrValues, SgrValues);
                sgr[0] = _selfGuided.Set;
                sgr[1] = _selfGuided.Xqd0;
                sgr[2] = _selfGuided.Xqd1;
                sgrReference[0] = sgr[1];
                sgrReference[1] = sgr[2];

                _wiener.Search(_windows, plane, view.Source, view.Stride, wienerReference);
                _wienerError[unit] = _wiener.Error;
                _wiener.Taps.CopyTo(_wienerTaps.AsSpan(unit * Av1RestorationCoder.WienerValues));
                _wiener.Taps.CopyTo(wienerReference);
            }
        }

        var bestType = FrameNone;
        double bestCost = 0;
        for (var unit = 0; unit < count; unit++)
            bestCost += _noneError[unit];
        for (var type = FrameWiener; type <= FrameSwitchable; type++)
        {
            var cost = Choose(plane, count, type, lambda, record: false);
            if (cost >= bestCost)
                continue;
            bestCost = cost;
            bestType = type;
        }

        _types[plane] = bestType;
        if (bestType != FrameNone)
            Choose(plane, count, bestType, lambda, record: true);
    }

    // The plane's cost under frame type `type`, each unit, in raster order, taking its cheapest choice; with `record`,
    // the choices are kept as the units of the plane.
    private double Choose(int plane, int count, int type, double lambda, bool record)
    {
        Span<int> wienerReference = stackalloc int[Av1RestorationCoder.WienerValues];
        Span<int> sgrReference = stackalloc int[Av1RestorationCoder.SelfGuidedValues];
        Span<int> scratch = stackalloc int[Av1RestorationCoder.WienerValues];
        Av1RestorationCoder.Reset(wienerReference, sgrReference);
        double total = 0;
        for (var unit = 0; unit < count; unit++)
        {
            var choice = Av1RestorationCoder.None;
            var best = _noneError[unit] + (lambda * TypeBits(type, Av1RestorationCoder.None));
            var taps = _wienerTaps.AsSpan(unit * Av1RestorationCoder.WienerValues, Av1RestorationCoder.WienerValues);
            var sgr = _sgrParameters.AsSpan(unit * SgrValues, SgrValues);
            if (type is FrameWiener or FrameSwitchable)
            {
                wienerReference.CopyTo(scratch);
                var bits = TypeBits(type, Av1RestorationCoder.Wiener) + Av1RestorationCoder.WriteWiener(null, plane, taps, scratch);
                var cost = _wienerError[unit] + (lambda * bits);
                if (cost < best)
                {
                    best = cost;
                    choice = Av1RestorationCoder.Wiener;
                }
            }

            if (type is FrameSelfGuided or FrameSwitchable)
            {
                sgrReference.CopyTo(scratch);
                var bits = TypeBits(type, Av1RestorationCoder.SelfGuided)
                           + Av1RestorationCoder.WriteSelfGuided(null, sgr[0], sgr[1], sgr[2], scratch);
                var cost = _sgrError[unit] + (lambda * bits);
                if (cost < best)
                {
                    best = cost;
                    choice = Av1RestorationCoder.SelfGuided;
                }
            }

            total += best;
            if (choice == Av1RestorationCoder.Wiener)
                taps.CopyTo(wienerReference);
            else if (choice == Av1RestorationCoder.SelfGuided)
                sgr[1..].CopyTo(sgrReference);
            if (!record)
                continue;
            var stored = _units[plane].AsSpan(unit * Values, Values);
            stored.Clear();
            stored[0] = choice;
            if (choice == Av1RestorationCoder.Wiener)
                taps.CopyTo(stored[1..]);
            else if (choice == Av1RestorationCoder.SelfGuided)
                sgr.CopyTo(stored[1..]);
        }

        return total;
    }

    private static double TypeBits(int frameType, int unitType) => frameType switch
    {
        FrameSwitchable => SwitchableBits[unitType],
        FrameWiener => WienerFlagBits[unitType == Av1RestorationCoder.None ? 0 : 1],
        _ => SgrFlagBits[unitType == Av1RestorationCoder.None ? 0 : 1],
    };

    // -log2 of each symbol's probability in a default CDF, held as 32768 less the CDF.
    private static double[] SymbolBits(ReadOnlySpan<ushort> cdf, int symbols)
    {
        var bits = new double[symbols];
        for (var s = 0; s < symbols; s++)
        {
            var high = s > 0 ? cdf[s - 1] : 32768;
            var low = s < symbols - 1 ? cdf[s] : 0;
            bits[s] = -Math.Log2((high - low) / 32768.0);
        }

        return bits;
    }

    private long NoneError(PlaneView view)
    {
        long error = 0;
        for (var stripe = 0; stripe < _windows.Count; stripe++)
        {
            for (var y = 0; y < _windows.Rows(stripe); y++)
            {
                var from = view.Source.AsSpan(((_windows.Top(stripe) + y) * view.Stride) + _windows.Left, _windows.Width);
                for (var x = 0; x < from.Length; x++)
                {
                    var d = from[x] - _windows.At(stripe, y, x);
                    error += d * d;
                }
            }
        }

        return error;
    }

    private void RentCandidates(int count)
    {
        if (_noneError.Length >= count)
            return;
        ReleaseCandidates();
        _noneError = ArrayPool<long>.Shared.Rent(count);
        _wienerError = ArrayPool<long>.Shared.Rent(count);
        _sgrError = ArrayPool<long>.Shared.Rent(count);
        _wienerTaps = ArrayPool<int>.Shared.Rent(count * Av1RestorationCoder.WienerValues);
        _sgrParameters = ArrayPool<int>.Shared.Rent(count * SgrValues);
    }

    private void ReleaseCandidates()
    {
        foreach (var buffer in (ReadOnlySpan<long[]>)[_noneError, _wienerError, _sgrError])
        {
            if (buffer.Length > 0)
                ArrayPool<long>.Shared.Return(buffer);
        }

        foreach (var buffer in (ReadOnlySpan<int[]>)[_wienerTaps, _sgrParameters])
        {
            if (buffer.Length > 0)
                ArrayPool<int>.Shared.Return(buffer);
        }

        _noneError = [];
        _wienerError = [];
        _sgrError = [];
        _wienerTaps = [];
        _sgrParameters = [];
    }
}
