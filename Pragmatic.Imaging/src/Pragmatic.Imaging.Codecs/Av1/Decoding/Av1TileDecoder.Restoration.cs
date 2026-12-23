// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The loop restoration units a superblock codes, <c>loop_restoration_read_sb_coeffs</c>: each unit's filter is
///     coded against the last one of its plane in the tile.
/// </summary>
internal sealed partial class Av1TileDecoder
{
    private const int RestoreNone = 0;
    private const int RestoreWiener = 1;
    private const int RestoreSgrproj = 2;
    private const int RestoreSwitchable = 3;

    /// <summary>The radii of <c>av1_sgr_params</c>: whether each of the two passes of a parameter set runs.</summary>
    private static ReadOnlySpan<byte> SgrRadius0 => [2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 0, 0, 0, 0, 2, 2];

    private static ReadOnlySpan<byte> SgrRadius1 => [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0];

    /// <summary>The reference Wiener taps 0 to 2 of each plane, vertical then horizontal.</summary>
    private readonly int[] _wienerReference = new int[3 * 6];

    private readonly int[] _sgrReference = new int[3 * 2];

    /// <summary>The values of one unit in <see cref="RestorationUnits" />: its type, then up to six coefficients.</summary>
    public const int RestorationUnitValues = 7;

    /// <summary>Each plane's restoration units as the tiles code them, in raster order, <see cref="RestorationUnitValues" /> apiece.</summary>
    public int[]?[] RestorationUnits { get; } = new int[]?[3];

    /// <summary><c>av1_reset_loop_restoration</c>.</summary>
    private void ResetRestorationReferences()
    {
        for (var plane = 0; plane < 3; plane++)
        {
            int[] taps = [3, -7, 15, 3, -7, 15];
            taps.CopyTo(_wienerReference, plane * 6);
            _sgrReference[plane * 2] = -32;
            _sgrReference[plane * 2 + 1] = 31;
        }
    }

    /// <summary>The restoration part of <c>decode_partition</c>, with <c>av1_loop_restoration_corners_in_sb</c>.</summary>
    private void ReadRestorationUnits(int miRow, int miCol)
    {
        for (var plane = 0; plane < _planes; plane++)
        {
            if (_frame.RestorationType[plane] == RestoreNone)
                continue;
            var ssx = plane == 0 ? 0 : _ssx;
            var ssy = plane == 0 ? 0 : _ssy;
            var size = _frame.RestorationUnitSize[plane];
            var planeWidth = (_frame.UpscaledWidth + ((1 << ssx) >> 1)) >> ssx;
            var planeHeight = (_frame.Height + ((1 << ssy) >> 1)) >> ssy;
            var horizontalUnits = Math.Max((planeWidth + (size >> 1)) / size, 1);
            var verticalUnits = Math.Max((planeHeight + (size >> 1)) / size, 1);
            RestorationUnits[plane] ??= new int[horizontalUnits * verticalUnits * RestorationUnitValues];

            var miToNumX = _frame.SuperresScaled ? (4 >> ssx) * _frame.SuperresDenominator : 4 >> ssx;
            var miToNumY = 4 >> ssy;
            var denomX = _frame.SuperresScaled ? size * 8 : size;
            var col0 = (miCol * miToNumX + denomX - 1) / denomX;
            var row0 = (miRow * miToNumY + size - 1) / size;
            var col1 = Math.Min(((miCol + _mibSize) * miToNumX + denomX - 1) / denomX, horizontalUnits);
            var row1 = Math.Min(((miRow + _mibSize) * miToNumY + size - 1) / size, verticalUnits);
            for (var row = row0; row < row1; row++)
            for (var col = col0; col < col1; col++)
                ReadRestorationUnit(plane, col + row * horizontalUnits);
        }
    }

    private void ReadRestorationUnit(int plane, int unit)
    {
        int type;
        switch (_frame.RestorationType[plane])
        {
            case RestoreSwitchable:
                type = _reader.Symbol(_cdf.SwitchableRestore(), 3);
                break;
            case RestoreWiener:
                type = _reader.Flag(_cdf.WienerRestore()) ? RestoreWiener : RestoreNone;
                break;
            default:
                type = _reader.Flag(_cdf.SgrprojRestore()) ? RestoreSgrproj : RestoreNone;
                break;
        }

        Span<int> coefficients = stackalloc int[6];
        var count = 0;
        if (type == RestoreWiener)
        {
            ReadWienerFilter(plane, coefficients);
            count = 6;
        }
        else if (type == RestoreSgrproj)
        {
            ReadSgrprojFilter(plane, coefficients);
            count = 3;
        }

        var stored = RestorationUnits[plane]!.AsSpan(unit * RestorationUnitValues, RestorationUnitValues);
        stored[0] = type;
        coefficients.CopyTo(stored[1..]);
        _observer.Restoration(plane, unit, type, coefficients[..count]);
    }

    /// <summary><c>read_wiener_filter</c>: taps 0 to 2 of the vertical then the horizontal filter; chroma has no tap 0.</summary>
    private void ReadWienerFilter(int plane, Span<int> taps)
    {
        var reference = _wienerReference.AsSpan(plane * 6, 6);
        for (var direction = 0; direction < 2; direction++)
        {
            var at = direction * 3;
            taps[at] = plane == 0 ? ReadRefSubexpFinite(16, 1, reference[at] + 5) - 5 : 0;
            taps[at + 1] = ReadRefSubexpFinite(32, 2, reference[at + 1] + 23) - 23;
            taps[at + 2] = ReadRefSubexpFinite(64, 3, reference[at + 2] + 17) - 17;
        }

        taps.CopyTo(reference);
    }

    /// <summary><c>read_sgrproj_filter</c>: the parameter set, then the projection of each pass that runs.</summary>
    private void ReadSgrprojFilter(int plane, Span<int> values)
    {
        var reference = _sgrReference.AsSpan(plane * 2, 2);
        var set = _reader.Literal(4);
        int xqd0, xqd1;
        if (SgrRadius0[set] == 0)
        {
            xqd0 = 0;
            xqd1 = ReadRefSubexpFinite(128, 4, reference[1] + 32) - 32;
        }
        else if (SgrRadius1[set] == 0)
        {
            xqd0 = ReadRefSubexpFinite(128, 4, reference[0] + 96) - 96;
            xqd1 = Math.Clamp(128 - xqd0, -32, 95);
        }
        else
        {
            xqd0 = ReadRefSubexpFinite(128, 4, reference[0] + 96) - 96;
            xqd1 = ReadRefSubexpFinite(128, 4, reference[1] + 32) - 32;
        }

        reference[0] = xqd0;
        reference[1] = xqd1;
        values[0] = set;
        values[1] = xqd0;
        values[2] = xqd1;
    }

    /// <summary><c>aom_read_primitive_refsubexpfin</c>.</summary>
    private int ReadRefSubexpFinite(int n, int k, int reference)
    {
        var value = ReadSubexpFinite(n, k);
        return (reference << 1) <= n
            ? InverseRecenter(reference, value)
            : n - 1 - InverseRecenter(n - 1 - reference, value);
    }

    /// <summary><c>aom_read_primitive_subexpfin</c>.</summary>
    private int ReadSubexpFinite(int n, int k)
    {
        var i = 0;
        var mk = 0;
        while (true)
        {
            var b = i != 0 ? k + i - 1 : k;
            var a = 1 << b;
            if (n <= mk + 3 * a)
                return ReadQuniform(n - mk) + mk;
            if (_reader.Bit() == 0)
                return _reader.Literal(b) + mk;
            i++;
            mk += a;
        }
    }

    /// <summary><c>aom_read_primitive_quniform</c>.</summary>
    private int ReadQuniform(int n)
    {
        if (n <= 1)
            return 0;
        var l = 32 - int.LeadingZeroCount(n);
        var m = (1 << l) - n;
        var v = _reader.Literal(l - 1);
        return v < m ? v : (v << 1) - m + _reader.Bit();
    }

    /// <summary><c>inv_recenter_nonneg</c>.</summary>
    private static int InverseRecenter(int reference, int value)
    {
        if (value > reference << 1)
            return value;
        return (value & 1) == 0 ? (value >> 1) + reference : reference - ((value + 1) >> 1);
    }
}
