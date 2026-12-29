using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Pragmatic.Imaging.Codecs.Arithmetic;

/// <summary>
///     The registers of the MQ decoder (ITU-T T.88 Annex E, T.800 Annex C) and the procedures over them: INITDEC, DECODE,
///     RENORMD and BYTEIN, in the software convention both specify. A context is a byte its owner keeps, the state index
///     shifted left once with the more probable symbol in the low bit, updated in place.
/// </summary>
/// <remarks>
///     A value type so that a hot loop can hold it in a local, its registers in machine registers, every procedure inlined
///     into it; <see cref="MqDecoder" /> keeps one for the callers that pass a decoder around. Past the end of the data it
///     is fed 0xFF00, as after a marker, so a truncated or hostile segment decodes to some symbols and never reads outside
///     its data.
/// </remarks>
internal struct MqState
{
    // For each context byte: Qe in the low 16 bits, the context after a more probable symbol in the next 8, after a less
    // probable one (its switch applied) in the top 8. One load where Table E.1 takes four.
    private static readonly uint[] Transitions = BuildTransitions();

    private readonly byte[] _data;
    private readonly int _end;
    private int _position;
    private uint _c;
    private uint _a;
    private int _ct;

    public MqState(ReadOnlyMemory<byte> data)
    {
        // The bytes are read one at a time on the hot path: from the array behind them, not through Memory.Span.
        if (MemoryMarshal.TryGetArray(data, out var segment))
            (_data, _position, _end) = (segment.Array!, segment.Offset, segment.Offset + segment.Count);
        else
            (_data, _position, _end) = (data.ToArray(), 0, data.Length);

        // INITDEC (T.88 Figure E.20, T.800 Figure C.20).
        _c = (uint)ByteAt(_position) << 16;
        ByteIn();
        _c <<= 7;
        _ct -= 7;
        _a = 0x8000;
    }

    /// <summary>DECODE (T.88 Figure E.15): the next symbol, 0 or 1, in <paramref name="context" />, which it updates.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Decode(ref byte context)
    {
        // A context is a byte, and the table has an entry for each of the 256.
        var transition = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(Transitions), context);
        var qe = transition & 0xFFFF;
        var mps = context & 1;
        int symbol;
        _a -= qe;
        // Whether the two subintervals are exchanged is decided arithmetically, not by a branch: it depends on the data,
        // and the symbol and the next context follow from it by an XOR and a shift of the transition word.
        if ((_c >> 16) < qe)
        {
            // LPS_EXCHANGE (Figure E.17): the interval below Qe is the less probable symbol's unless it is the larger one.
            var exchanged = _a < qe ? 1 : 0;
            symbol = mps ^ exchanged ^ 1;
            context = (byte)(transition >> (24 - 8 * exchanged));
            _a = qe;
        }
        else
        {
            _c -= qe << 16;
            if ((_a & 0x8000) != 0)
                return mps;

            // MPS_EXCHANGE (Figure E.16).
            var exchanged = _a < qe ? 1 : 0;
            symbol = mps ^ exchanged;
            context = (byte)(transition >> (16 + 8 * exchanged));
        }

        // RENORMD (Figure E.18): A doubled until its top bit is set, C with it, a byte read in each time CT runs out.
        // When the bits CT still holds cover the whole shift, it is done at once.
        var shift = BitOperations.LeadingZeroCount(_a) - 16;
        if (shift <= _ct)
        {
            _a <<= shift;
            _c <<= shift;
            _ct -= shift;
            return symbol;
        }

        do
        {
            if (_ct == 0)
                ByteIn();
            _a <<= 1;
            _c <<= 1;
            _ct--;
        }
        while ((_a & 0x8000) == 0);

        return symbol;
    }

    // BYTEIN (Figure E.19): after 0xFF a byte above 0x8F is a marker, which is not read; 1s are fed in its place.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ByteIn()
    {
        if (ByteAt(_position) == 0xFF)
        {
            if (ByteAt(_position + 1) > 0x8F)
            {
                _c += 0xFF00;
                _ct = 8;
            }
            else
            {
                _position++;
                _c += (uint)ByteAt(_position) << 9;
                _ct = 7;
            }
        }
        else
        {
            _position++;
            _c += (uint)ByteAt(_position) << 8;
            _ct = 8;
        }
    }

    // A byte past the end reads as 0xFF, so the end behaves as a marker does.
    private readonly int ByteAt(int index) => index < _end ? _data[index] : 0xFF;

    private static uint[] BuildTransitions()
    {
        var table = new uint[256];
        for (var state = 0; state < MqStates.Qe.Length; state++)
        {
            for (var mps = 0; mps < 2; mps++)
            {
                var afterMps = (MqStates.NextMps[state] << 1) | mps;
                var afterLps = (MqStates.NextLps[state] << 1) | (MqStates.Switch[state] ? 1 - mps : mps);
                table[(state << 1) | mps] = MqStates.Qe[state] | ((uint)afterMps << 16) | ((uint)afterLps << 24);
            }
        }

        return table;
    }
}
