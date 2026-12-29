using Pragmatic.Imaging.Codecs.Arithmetic;

namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     Tier-1 (T.800 Annex D): decodes a code-block's coding passes, significance propagation, magnitude refinement and
///     cleanup, from its segments, into signed coefficients. A coefficient is kept at twice its magnitude plus half its
///     lowest decoded bit-plane, the midpoint of what the passes left undecided, as OpenJPEG keeps it; the caller halves
///     it, or scales it by half the step size.
/// </summary>
/// <remarks>
///     The state is kept as OpenJPEG keeps it, one word per column of a stripe: the significance of the 3 x 6 window
///     around the column's four coefficients, the signs of its six rows, and which of the four were visited or refined,
///     kept up to date as each coefficient becomes significant. A coefficient's context is then a shift and one table
///     lookup, and a column with nothing to do in a pass is passed over on one load. Reused from block to block: its
///     buffers grow to the largest code-block, at most 4096 coefficients.
/// </remarks>
internal sealed partial class Jpeg2000BlockDecoder
{
    // A column word: bit 3 * (row + 1) + (column + 1) is the significance of row -1 to 4 and column -1 to 1 around the
    // column; bit SignShift + row + 1 the sign (1 negative) of the column's own row -1 to 4; bit VisitedShift + row and
    // RefinedShift + row the state of its row 0 to 3. Shifted right by 3 * row, the low nine bits are a row's window.
    private const uint Window = 0x3FFFF;
    private const int SignShift = 18, VisitedShift = 24, RefinedShift = 28;
    private const uint AllVisited = 0xFu << VisitedShift;
    private const uint Itself = 1 << 4, AroundItself = 0x1FF & ~Itself;
    private const uint OwnRows = (1u << 4) | (1u << 7) | (1u << 10) | (1u << 13);

    // In vertically causal mode the stripe below is not yet coded and counts as insignificant for the last row (D.7):
    // the row below a row's window, and the row below a column's whole window.
    private const uint WindowAbove = 0x3F, WindowBelowStripe = 7u << 15;

    private readonly byte[] _contexts = new byte[Jpeg2000Contexts.Count];
    private uint[] _words = [];
    private int[] _coefficients = [];
    private byte[] _joined = [];
    private int _width, _height, _stride, _zero;
    private uint _lastRowWindow, _runMask;

    /// <summary>
    ///     Decodes <paramref name="block" /> of a <paramref name="kind" /> band, whose magnitudes have
    ///     <paramref name="magnitudeBits" /> bits before its zero bit-planes, in the code-block style
    ///     <paramref name="style" />, with its segments' bytes in <paramref name="data" />. The coefficients are the first
    ///     width x height of the span returned, in rows.
    /// </summary>
    public Span<int> Decode(Jpeg2000CodeBlock block, Jpeg2000BandKind kind, int magnitudeBits, int style, ReadOnlyMemory<byte> data)
    {
        _width = block.Width;
        _height = block.Height;
        _stride = _width + 2;
        _zero = Jpeg2000Contexts.Group(kind) * 512;
        var causal = (style & Jpeg2000CodingStyle.VerticallyCausal) != 0;
        _lastRowWindow = causal ? WindowAbove : 0x1FF;
        _runMask = (Window | AllVisited) & (causal ? ~WindowBelowStripe : ~0u);
        var count = _width * _height;
        // A stripe of four rows per word row, and a border all round that nothing reads as significant.
        var words = _stride * ((_height + 3) / 4 + 2);
        if (_coefficients.Length < count)
            _coefficients = new int[count];
        if (_words.Length < words)
            _words = new uint[words];
        _coefficients.AsSpan(0, count).Clear();
        _words.AsSpan(0, words).Clear();
        Jpeg2000Contexts.Reset(_contexts);

        // The plane a pass codes, plus one: the cleanup of the most significant plane comes first.
        var plane = magnitudeBits - block.ZeroBitPlanes;
        if (plane > 30)
            throw new ImageDecodeException($"JPEG 2000: a code-block has {plane} bit-planes, past the 30 this decoder holds.");

        var pass = 0;
        foreach (var segment in block.Segments)
        {
            var bytes = Join(segment, data);
            // A raw segment has no arithmetic decoder: its passes read the raw one, and never touch the default state.
            var mq = segment.IsRaw ? default : new MqState(bytes);
            var raw = segment.IsRaw ? new Jpeg2000RawDecoder(bytes) : null;
            for (var i = 0; i < segment.Passes && plane > 0; i++, pass++)
            {
                switch (pass % 3)
                {
                    case 1:
                        if (raw is null)
                            Significance(ref mq, plane);
                        else
                            RawSignificance(raw, plane);
                        break;
                    case 2:
                        if (raw is null)
                            Refinement(ref mq, plane);
                        else
                            RawRefinement(raw, plane);
                        break;
                    default:
                        Cleanup(ref mq, plane);
                        if ((style & Jpeg2000CodingStyle.SegmentationSymbols) != 0)
                        {
                            for (var s = 0; s < 4; s++)
                                mq.Decode(ref _contexts[Jpeg2000Contexts.Uniform]);
                        }

                        plane--;
                        break;
                }

                if ((style & Jpeg2000CodingStyle.Reset) != 0)
                    Jpeg2000Contexts.Reset(_contexts);
            }
        }

        return _coefficients.AsSpan(0, count);
    }

    private ReadOnlyMemory<byte> Join(Jpeg2000CodeBlockSegment segment, ReadOnlyMemory<byte> data)
    {
        if (segment.Pieces.Count == 1)
            return data.Slice(segment.Pieces[0].Offset, segment.Pieces[0].Length);
        var length = segment.Length;
        if (_joined.Length < length)
            _joined = new byte[Math.Max(length, 2 * _joined.Length)];
        var offset = 0;
        foreach (var (start, size) in segment.Pieces)
        {
            data.Span.Slice(start, size).CopyTo(_joined.AsSpan(offset));
            offset += size;
        }

        return _joined.AsMemory(0, length);
    }
}
