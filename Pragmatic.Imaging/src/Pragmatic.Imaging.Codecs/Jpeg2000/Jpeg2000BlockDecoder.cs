using Pragmatic.Imaging.Codecs.Arithmetic;

namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     Tier-1 (T.800 Annex D): decodes a code-block's coding passes, significance propagation, magnitude refinement and
///     cleanup, from its segments, into signed coefficients. A coefficient is kept at twice its magnitude plus half its
///     lowest decoded bit-plane, the midpoint of what the passes left undecided, as OpenJPEG keeps it; the caller halves
///     it, or scales it by half the step size.
/// </summary>
/// <remarks>
///     Reused from block to block: its buffers grow to the largest code-block, at most 4096 coefficients.
/// </remarks>
internal sealed class Jpeg2000BlockDecoder
{
    private const int Significant = 1, Visited = 2, Refined = 4, Negative = 8;

    private readonly byte[] _contexts = new byte[Jpeg2000Contexts.Count];
    private int[] _flags = [];
    private int[] _coefficients = [];
    private byte[] _joined = [];
    private int _width, _height, _stride, _group;
    private bool _causal;

    /// <summary>
    ///     Decodes <paramref name="block" /> of a <paramref name="kind" /> band, whose magnitudes have
    ///     <paramref name="magnitudeBits" /> bits before its zero bit-planes, in the code-block style
    ///     <paramref name="style" />, with its segments' bytes in <paramref name="data" />. The coefficients are the first
    ///     width x height of the span returned, in rows.
    /// </summary>
    public ReadOnlySpan<int> Decode(Jpeg2000CodeBlock block, Jpeg2000BandKind kind, int magnitudeBits, int style, ReadOnlyMemory<byte> data)
    {
        _width = block.Width;
        _height = block.Height;
        _stride = _width + 2;
        _group = Jpeg2000Contexts.Group(kind);
        _causal = (style & Jpeg2000CodingStyle.VerticallyCausal) != 0;
        var count = _width * _height;
        if (_coefficients.Length < count)
            _coefficients = new int[count];
        if (_flags.Length < _stride * (_height + 2))
            _flags = new int[_stride * (_height + 2)];
        _coefficients.AsSpan(0, count).Clear();
        _flags.AsSpan(0, _stride * (_height + 2)).Clear();
        Jpeg2000Contexts.Reset(_contexts);

        // The plane a pass codes, plus one: the cleanup of the most significant plane comes first.
        var plane = magnitudeBits - block.ZeroBitPlanes;
        if (plane > 30)
            throw new ImageDecodeException($"JPEG 2000: a code-block has {plane} bit-planes, past the 30 this decoder holds.");

        var pass = 0;
        foreach (var segment in block.Segments)
        {
            var bytes = Join(segment, data);
            MqDecoder? mq = segment.IsRaw ? null : new MqDecoder(bytes);
            var raw = segment.IsRaw ? new Jpeg2000RawDecoder(bytes) : null;
            for (var i = 0; i < segment.Passes && plane > 0; i++, pass++)
            {
                switch (pass % 3)
                {
                    case 1:
                        Significance(mq, raw, plane);
                        break;
                    case 2:
                        Refinement(mq, raw, plane);
                        break;
                    default:
                        Cleanup(mq!, plane);
                        if ((style & Jpeg2000CodingStyle.SegmentationSymbols) != 0)
                        {
                            for (var s = 0; s < 4; s++)
                                mq!.Decode(ref _contexts[Jpeg2000Contexts.Uniform]);
                        }

                        ClearVisited();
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

    private void Significance(MqDecoder? mq, Jpeg2000RawDecoder? raw, int plane)
    {
        var oneAndHalf = (1 << plane) | (1 << (plane - 1));
        for (var y0 = 0; y0 < _height; y0 += 4)
        {
            var y1 = Math.Min(y0 + 4, _height);
            for (var x = 0; x < _width; x++)
            {
                for (var y = y0; y < y1; y++)
                {
                    var f = Flag(x, y);
                    if ((_flags[f] & Significant) != 0)
                        continue;
                    var context = ZeroContext(f, y);
                    if (context == 0)
                        continue;
                    _flags[f] |= Visited;
                    var bit = raw?.ReadBit() ?? mq!.Decode(ref _contexts[context]);
                    if (bit == 1)
                        BecomeSignificant(mq, raw, x, y, f, oneAndHalf);
                }
            }
        }
    }

    private void Refinement(MqDecoder? mq, Jpeg2000RawDecoder? raw, int plane)
    {
        var half = 1 << (plane - 1);
        for (var y0 = 0; y0 < _height; y0 += 4)
        {
            var y1 = Math.Min(y0 + 4, _height);
            for (var x = 0; x < _width; x++)
            {
                for (var y = y0; y < y1; y++)
                {
                    var f = Flag(x, y);
                    var flags = _flags[f];
                    if ((flags & (Significant | Visited)) != Significant)
                        continue;
                    int bit;
                    if (raw is not null)
                    {
                        bit = raw.ReadBit();
                    }
                    else
                    {
                        var context = (flags & Refined) != 0 ? 16 : Neighbours(f, y) > 0 ? 15 : 14;
                        bit = mq!.Decode(ref _contexts[context]);
                    }

                    var step = bit == 1 ? half : -half;
                    ref var coefficient = ref _coefficients[y * _width + x];
                    coefficient += coefficient < 0 ? -step : step;
                    _flags[f] = flags | Refined;
                }
            }
        }
    }

    private void Cleanup(MqDecoder mq, int plane)
    {
        var oneAndHalf = (1 << plane) | (1 << (plane - 1));
        for (var y0 = 0; y0 < _height; y0 += 4)
        {
            var y1 = Math.Min(y0 + 4, _height);
            for (var x = 0; x < _width; x++)
            {
                var y = y0;
                if (y1 - y0 == 4 && RunCanStart(x, y0))
                {
                    if (mq.Decode(ref _contexts[Jpeg2000Contexts.RunLength]) == 0)
                        continue;
                    var run = mq.Decode(ref _contexts[Jpeg2000Contexts.Uniform]) << 1;
                    run |= mq.Decode(ref _contexts[Jpeg2000Contexts.Uniform]);
                    y = y0 + run;
                    BecomeSignificant(mq, null, x, y, Flag(x, y), oneAndHalf);
                    y++;
                }

                for (; y < y1; y++)
                {
                    var f = Flag(x, y);
                    if ((_flags[f] & (Significant | Visited)) != 0)
                        continue;
                    if (mq.Decode(ref _contexts[ZeroContext(f, y)]) == 1)
                        BecomeSignificant(mq, null, x, y, f, oneAndHalf);
                }
            }
        }
    }

    // Four coefficients of a column in a full stripe, none significant or visited, none with a significant neighbour.
    private bool RunCanStart(int x, int y0)
    {
        for (var y = y0; y < y0 + 4; y++)
        {
            var f = Flag(x, y);
            if ((_flags[f] & (Significant | Visited)) != 0 || Neighbours(f, y) != 0)
                return false;
        }

        return true;
    }

    private void BecomeSignificant(MqDecoder? mq, Jpeg2000RawDecoder? raw, int x, int y, int f, int magnitude)
    {
        int negative;
        if (raw is not null)
        {
            negative = raw.ReadBit();
        }
        else
        {
            var (context, xor) = SignContext(f, y);
            negative = mq!.Decode(ref _contexts[context]) ^ xor;
        }

        _coefficients[y * _width + x] = negative == 1 ? -magnitude : magnitude;
        _flags[f] |= Significant | (negative == 1 ? Negative : 0);
    }

    private int ZeroContext(int f, int y)
    {
        var south = SouthVisible(y);
        var h = Sig(f - 1) + Sig(f + 1);
        var v = Sig(f - _stride) + (south ? Sig(f + _stride) : 0);
        var d = Sig(f - _stride - 1) + Sig(f - _stride + 1) + (south ? Sig(f + _stride - 1) + Sig(f + _stride + 1) : 0);
        return Jpeg2000Contexts.Zero(_group, h, v, d);
    }

    private int Neighbours(int f, int y)
    {
        var south = SouthVisible(y);
        return Sig(f - 1) + Sig(f + 1) + Sig(f - _stride) + Sig(f - _stride - 1) + Sig(f - _stride + 1)
            + (south ? Sig(f + _stride) + Sig(f + _stride - 1) + Sig(f + _stride + 1) : 0);
    }

    private (int Context, int Xor) SignContext(int f, int y)
    {
        var h = Math.Clamp(Contribution(f - 1) + Contribution(f + 1), -1, 1);
        var v = Math.Clamp(Contribution(f - _stride) + (SouthVisible(y) ? Contribution(f + _stride) : 0), -1, 1);
        return Jpeg2000Contexts.Sign(h, v);
    }

    // In vertically causal mode, the stripe below is not yet coded and counts as insignificant (D.7).
    private bool SouthVisible(int y) => !_causal || (y & 3) != 3;

    private int Sig(int f) => _flags[f] & Significant;

    private int Contribution(int f) => (_flags[f] & Significant) == 0 ? 0 : (_flags[f] & Negative) != 0 ? -1 : 1;

    private int Flag(int x, int y) => (y + 1) * _stride + x + 1;

    private void ClearVisited()
    {
        var flags = _flags.AsSpan(0, _stride * (_height + 2));
        for (var i = 0; i < flags.Length; i++)
            flags[i] &= ~Visited;
    }
}
