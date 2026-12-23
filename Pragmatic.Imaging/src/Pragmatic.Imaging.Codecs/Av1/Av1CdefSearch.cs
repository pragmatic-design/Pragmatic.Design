// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.Buffers;
using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     Chooses the CDEF of a key frame and applies it, as libaom's <c>av1_cdef_search</c> does at its first fast level: every
///     64×64 superblock that codes coefficients is filtered at each of 32 luma and 32 chroma strengths, the squared error
///     against the source kept for each; then up to eight presets of a luma and a chroma strength are chosen together, one
///     at a time and refined once, for each of 1, 2, 4 and 8 presets; the count whose error plus λ times its bits is least
///     is signalled, and each superblock takes its cheapest preset.
/// </summary>
/// <remarks>
///     A superblock's filter reads the deblocked frame only (<see cref="Av1Cdef" />), never a neighbour's CDEF, so the
///     error of each strength is that superblock's alone, and the frame's error is their sum: the search is exact for what
///     the decoder shows.
/// </remarks>
internal sealed partial class Av1CdefSearch
{
    /// <summary>The most presets a frame header holds: <c>cdef_bits</c> of 3.</summary>
    public const int MostPresets = 8;

    // libaom's priconv_lvl1 (CDEF_FAST_SEARCH_LVL1): the primary strengths tried, each with the four secondary ones.
    private static ReadOnlySpan<byte> Primaries => [0, 1, 2, 3, 5, 7, 10, 13];

    private const int Strengths = 32;
    private const int Border = Av1CdefKernel.Border;
    private const int WindowStride = Av1CdefKernel.WindowStride;

    private readonly short[] _window = new short[Av1CdefKernel.WindowLength];
    private readonly int[] _direction = new int[64];
    private readonly int[] _variance = new int[64];
    private readonly int[] _blocks = new int[64];
    private readonly byte[] _scratch = new byte[64];
    private readonly byte[] _lumaStrengths = new byte[MostPresets];
    private readonly byte[] _chromaStrengths = new byte[MostPresets];
    private readonly int[] _set = new int[MostPresets];
    private readonly int[] _bestSet = new int[MostPresets];

    private long[] _lumaError = [];
    private long[] _chromaError = [];
    private long[] _cheapest = [];
    private int[] _choice = [];
    private int _superblockCols;
    private int _superblockRows;

    /// <summary>Whether the frame is searched for its CDEF at all; without, one preset of zero strength filters nothing.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The damping of the frame: libaom's, from the base quantizer.</summary>
    public int Damping { get; private set; }

    /// <summary><c>cdef_bits</c>: the frame has <c>1 &lt;&lt; Bits</c> presets.</summary>
    public int Bits { get; private set; }

    /// <summary>Each preset's luma strength, its primary times four plus its secondary's code.</summary>
    public ReadOnlySpan<byte> LumaStrengths => _lumaStrengths.AsSpan(0, 1 << Bits);

    /// <summary>Each preset's chroma strength, coded as <see cref="LumaStrengths" />.</summary>
    public ReadOnlySpan<byte> ChromaStrengths => _chromaStrengths.AsSpan(0, 1 << Bits);

    /// <summary>The preset of the superblock at <paramref name="row" /> and <paramref name="column" />, or -1 when it codes none.</summary>
    public int PresetOf(int row, int column) => _choice[(row * _superblockCols) + column];

    /// <summary>
    ///     Chooses the presets for <paramref name="frame" />, whose reconstruction <paramref name="deblocked" /> holds a copy
    ///     of as the loop filter left it, and filters the reconstruction with them.
    /// </summary>
    public void Run(Av1Frame frame, Av1Planes deblocked)
    {
        Damping = 3 + (frame.BaseQIndex >> 6);
        _superblockCols = (frame.MiCols + 15) >> 4;
        _superblockRows = (frame.MiRows + 15) >> 4;
        var superblocks = _superblockCols * _superblockRows;
        Rent(superblocks);
        var chroma = !frame.Source.Monochrome;

        var coded = 0;
        for (var sb = 0; sb < superblocks; sb++)
        {
            var count = Blocks(frame, sb);
            _choice[sb] = count == 0 ? -1 : 0;
            if (count == 0 || !Enabled)
                continue;
            coded++;
            MeasureLuma(frame, deblocked, sb, count);
            if (chroma)
            {
                MeasureChroma(frame, deblocked, sb, count, 1);
                MeasureChroma(frame, deblocked, sb, count, 2);
            }
        }

        if (!Enabled)
        {
            Bits = 0;
            _lumaStrengths[0] = 0;
            _chromaStrengths[0] = 0;
            return;
        }

        Choose(superblocks, coded, chroma, frame.Lambda);
        for (var sb = 0; sb < superblocks; sb++)
        {
            if (_choice[sb] < 0)
                continue;
            var count = Blocks(frame, sb);
            Apply(frame, deblocked, sb, count, 0, _lumaStrengths[_choice[sb]]);
            if (!chroma)
                continue;
            Apply(frame, deblocked, sb, count, 1, _chromaStrengths[_choice[sb]]);
            Apply(frame, deblocked, sb, count, 2, _chromaStrengths[_choice[sb]]);
        }
    }

    /// <summary>Gives the per-superblock buffers back to the pool.</summary>
    public void Release()
    {
        Return(ref _lumaError);
        Return(ref _chromaError);
        Return(ref _cheapest);
        if (_choice.Length > 0)
            ArrayPool<int>.Shared.Return(_choice);
        _choice = [];
    }

    // Strength index i of the 32: primary Primaries[i >> 2], secondary code i & 3, coded as the frame header codes it.
    private static byte StrengthOf(int index) => (byte)((Primaries[index >> 2] * 4) + (index & 3));

    // The superblock's 8×8 blocks that code coefficients, each as row * 8 + column, into _blocks: CDEF filters only them.
    private int Blocks(Av1Frame frame, int sb)
    {
        var miRow = (sb / _superblockCols) * 16;
        var miCol = (sb % _superblockCols) * 16;
        var rows = Math.Min(frame.MiRows - miRow, 16);
        var cols = Math.Min(frame.MiCols - miCol, 16);
        var count = 0;
        for (var r = 0; r < rows; r += 2)
        {
            for (var c = 0; c < cols; c += 2)
            {
                if (!frame.Skips[(((miRow + r) >> 1) * frame.BlockCols) + ((miCol + c) >> 1)])
                    _blocks[count++] = ((r >> 1) * 8) + (c >> 1);
            }
        }

        return count;
    }

    private void MeasureLuma(Av1Frame frame, Av1Planes deblocked, int sb, int count)
    {
        var (originX, originY) = Origin(sb, 0);
        var stride = deblocked.LumaWidth;
        for (var i = 0; i < count; i++)
        {
            var block = _blocks[i];
            _direction[block] = Av1CdefKernel.FindDirection(
                deblocked.Y, stride, originY + ((block >> 3) * 8), originX + ((block & 7) * 8), out _variance[block]);
        }

        Av1CdefKernel.FillWindow(_window, deblocked.Y, stride, originX, originY, 64, 64, frame.MiCols * 4, frame.MiRows * 4);
        var errors = _lumaError.AsSpan(sb * Strengths, Strengths);
        for (var s = 0; s < Strengths; s++)
        {
            var strength = StrengthOf(s);
            var kernel = new Av1CdefKernel(_window, Damping, Secondary(strength));
            long error = 0;
            for (var i = 0; i < count; i++)
            {
                var block = _blocks[i];
                var level = strength >> 2;
                var row = (block >> 3) * 8;
                var column = (block & 7) * 8;
                kernel.FilterBlock(_scratch, 8, ((row + Border) * WindowStride) + column + Border, 8, 8,
                    Av1CdefKernel.AdjustStrength(level, _variance[block]), level != 0 ? _direction[block] : 0);
                error += Error(frame.Source.Y, stride, originX + column, originY + row, 8);
            }

            errors[s] = error;
        }
    }

    private void MeasureChroma(Av1Frame frame, Av1Planes deblocked, int sb, int count, int plane)
    {
        var (originX, originY) = Origin(sb, 1);
        var stride = deblocked.ChromaWidth;
        var samples = plane == 1 ? deblocked.U : deblocked.V;
        var source = plane == 1 ? frame.Source.U : frame.Source.V;
        Av1CdefKernel.FillWindow(_window, samples, stride, originX, originY, 32, 32, frame.MiCols * 2, frame.MiRows * 2);
        var errors = _chromaError.AsSpan(sb * Strengths, Strengths);
        if (plane == 1)
            errors.Clear();
        for (var s = 0; s < Strengths; s++)
        {
            var strength = StrengthOf(s);
            var kernel = new Av1CdefKernel(_window, Damping - 1, Secondary(strength));
            long error = 0;
            for (var i = 0; i < count; i++)
            {
                var block = _blocks[i];
                var level = strength >> 2;
                var row = (block >> 3) * 4;
                var column = (block & 7) * 4;
                kernel.FilterBlock(_scratch, 4, ((row + Border) * WindowStride) + column + Border, 4, 4, level,
                    level != 0 ? _direction[block] : 0);
                error += Error(source, stride, originX + column, originY + row, 4);
            }

            errors[s] += error;
        }
    }

    // The superblock's coded blocks of one plane filtered at strength from the deblocked copy into the reconstruction.
    private void Apply(Av1Frame frame, Av1Planes deblocked, int sb, int count, int plane, int strength)
    {
        var level = strength >> 2;
        var secondary = Secondary(strength);
        // Luma at zero strength changes nothing; it is not filtered, but its directions are still needed by chroma.
        if (plane == 0)
        {
            var (lumaX, lumaY) = Origin(sb, 0);
            for (var i = 0; i < count; i++)
            {
                var block = _blocks[i];
                _direction[block] = Av1CdefKernel.FindDirection(
                    deblocked.Y, deblocked.LumaWidth, lumaY + ((block >> 3) * 8), lumaX + ((block & 7) * 8), out _variance[block]);
            }
        }

        if (level == 0 && secondary == 0)
            return;
        var sub = plane == 0 ? 0 : 1;
        var (originX, originY) = Origin(sb, sub);
        var stride = plane == 0 ? deblocked.LumaWidth : deblocked.ChromaWidth;
        var from = plane == 0 ? deblocked.Y : plane == 1 ? deblocked.U : deblocked.V;
        var to = plane == 0 ? frame.Recon.Y : plane == 1 ? frame.Recon.U : frame.Recon.V;
        var size = 8 >> sub;
        Av1CdefKernel.FillWindow(_window, from, stride, originX, originY, 64 >> sub, 64 >> sub, (frame.MiCols * 4) >> sub, (frame.MiRows * 4) >> sub);
        var kernel = new Av1CdefKernel(_window, Damping - sub, secondary);
        for (var i = 0; i < count; i++)
        {
            var block = _blocks[i];
            var row = (block >> 3) * size;
            var column = (block & 7) * size;
            var primary = plane == 0 ? Av1CdefKernel.AdjustStrength(level, _variance[block]) : level;
            kernel.FilterBlock(to.AsSpan(((originY + row) * stride) + originX + column), stride,
                ((row + Border) * WindowStride) + column + Border, size, size, primary, level != 0 ? _direction[block] : 0);
        }
    }

    // The squared error of the filtered block in _scratch, n wide, against the source block at (x, y).
    private long Error(byte[] source, int stride, int x, int y, int n)
    {
        long sum = 0;
        for (var row = 0; row < n; row++)
        {
            var from = source.AsSpan(((y + row) * stride) + x, n);
            var filtered = _scratch.AsSpan(row * n, n);
            for (var col = 0; col < n; col++)
            {
                var d = from[col] - filtered[col];
                sum += d * d;
            }
        }

        return sum;
    }

    // The secondary strength a strength codes: 0, 1, 2 or 4.
    private static int Secondary(int strength)
    {
        var code = strength & 3;
        return code == 3 ? 4 : code;
    }

    private (int X, int Y) Origin(int sb, int sub) =>
        (((sb % _superblockCols) * 64) >> sub, ((sb / _superblockCols) * 64) >> sub);

    private void Rent(int superblocks)
    {
        Release();
        _lumaError = ArrayPool<long>.Shared.Rent(superblocks * Strengths);
        _chromaError = ArrayPool<long>.Shared.Rent(superblocks * Strengths);
        _chromaError.AsSpan(0, superblocks * Strengths).Clear();
        _cheapest = ArrayPool<long>.Shared.Rent(superblocks);
        _choice = ArrayPool<int>.Shared.Rent(superblocks);
    }

    private static void Return(ref long[] buffer)
    {
        if (buffer.Length > 0)
            ArrayPool<long>.Shared.Return(buffer);
        buffer = [];
    }
}
