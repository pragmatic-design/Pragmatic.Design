namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>
///     Decodes one scan of an arithmetic-coded frame (ITU T.81, Annexes D, F.2.4 and G.1.3) into the components' coefficients,
///     sequential or progressive. The coefficients are stored as the Huffman decoder's progressive path stores them, natural
///     order and not dequantised, for the one transform after the last scan. The contexts of every table the scan uses start
///     from state 0 at the scan and at each restart, as F.1.4.4 and G.1.3 say.
/// </summary>
internal ref struct JpegArithmeticScanDecoder
{
    private const int DcBins = 64;
    private const int AcBins = 256;

    private readonly ReadOnlySpan<byte> _data;
    private readonly JpegFrame _frame;
    private readonly JpegScan _scan;
    private readonly JpegArithmeticConditioning _conditioning;
    private readonly int _restartInterval;
    private readonly byte[] _dcBins;
    private readonly byte[] _acBins;
    private readonly int[] _dcContext;
    private int _position;
    private bool _atMarker;
    private long _code;
    private long _interval;
    private int _shift;
    private byte _fixedHalf;

    public JpegArithmeticScanDecoder(ReadOnlySpan<byte> data, int position, JpegFrame frame, JpegScan scan,
        JpegArithmeticConditioning conditioning, int restartInterval)
    {
        _data = data;
        _position = position;
        _frame = frame;
        _scan = scan;
        _conditioning = conditioning;
        _restartInterval = restartInterval;
        _dcBins = new byte[4 * DcBins];
        _acBins = new byte[4 * AcBins];
        _dcContext = new int[scan.Components.Length];
        _fixedHalf = JpegArithmeticStates.FixedHalf;
    }

    /// <summary>Decodes the scan and returns a position at or before the marker that ends it.</summary>
    public int Decode()
    {
        Reset();
        if (_scan.Components.Length == 1)
            DecodeNonInterleaved();
        else
            DecodeInterleaved();
        return _position;
    }

    private void DecodeNonInterleaved()
    {
        var c = _scan.Components[0];
        var sinceRestart = 0;
        for (var row = 0; row < c.BlocksPerColumn; row++)
        {
            for (var col = 0; col < c.BlocksPerLine; col++)
            {
                if (_restartInterval > 0 && sinceRestart == _restartInterval)
                {
                    Restart();
                    sinceRestart = 0;
                }

                DecodeBlock(0, row, col);
                sinceRestart++;
            }
        }
    }

    private void DecodeInterleaved()
    {
        var sinceRestart = 0;
        for (var mcuRow = 0; mcuRow < _frame.McusPerColumn; mcuRow++)
        {
            for (var mcuCol = 0; mcuCol < _frame.McusPerLine; mcuCol++)
            {
                if (_restartInterval > 0 && sinceRestart == _restartInterval)
                {
                    Restart();
                    sinceRestart = 0;
                }

                for (var i = 0; i < _scan.Components.Length; i++)
                {
                    var c = _scan.Components[i];
                    for (var v = 0; v < c.VerticalFactor; v++)
                    {
                        for (var h = 0; h < c.HorizontalFactor; h++)
                            DecodeBlock(i, mcuRow * c.VerticalFactor + v, mcuCol * c.HorizontalFactor + h);
                    }
                }

                sinceRestart++;
            }
        }
    }

    private void DecodeBlock(int index, int blockRow, int blockCol)
    {
        var c = _scan.Components[index];
        var block = c.Coefficients.AsSpan((blockRow * c.PaddedBlocksPerLine + blockCol) * 64, 64);
        if (!_frame.Progressive)
        {
            block.Clear();
            block[0] = (short)DecodeDc(index, c);
            DecodeAc(c, block, 1, 63, 0);
        }
        else if (_scan.SpectralStart == 0)
        {
            if (_scan.ApproximationHigh == 0)
                block[0] = (short)(DecodeDc(index, c) << _scan.ApproximationLow);
            else if (DecodeBit(ref _fixedHalf) != 0)
                block[0] |= (short)(1 << _scan.ApproximationLow);
        }
        else if (_scan.ApproximationHigh == 0)
        {
            DecodeAc(c, block, _scan.SpectralStart, _scan.SpectralEnd, _scan.ApproximationLow);
        }
        else
        {
            RefineAc(c, block);
        }
    }

    /// <summary>F.2.4.1: the DC difference, its context the category of the previous one; returns the new prediction.</summary>
    private int DecodeDc(int index, JpegComponent c)
    {
        var table = c.DcTableId * DcBins;
        var at = table + _dcContext[index];
        if (DecodeBit(ref _dcBins[at]) == 0)
        {
            _dcContext[index] = 0;
            return c.DcPrediction;
        }

        var sign = DecodeBit(ref _dcBins[at + 1]);
        at += 2 + sign;
        // F.23: the magnitude category, unary, the first bin in the context's own area and the rest from X1 = 20 on.
        var magnitude = DecodeBit(ref _dcBins[at]);
        if (magnitude != 0)
        {
            at = table + 20;
            while (DecodeBit(ref _dcBins[at]) != 0)
            {
                if ((magnitude <<= 1) == 0x8000)
                    throw new ImageDecodeException("JPEG arithmetic-coded DC difference is wider than 15 bits.");
                at++;
            }
        }

        // F.1.4.4.1.2: the category this difference gives the next one's context.
        if (magnitude < (1 << _conditioning.DcLower[c.DcTableId]) >> 1)
            _dcContext[index] = 0;
        else if (magnitude > (1 << _conditioning.DcUpper[c.DcTableId]) >> 1)
            _dcContext[index] = 12 + sign * 4;
        else
            _dcContext[index] = 4 + sign * 4;

        var difference = MagnitudeBits(_dcBins, at + 14, magnitude);
        c.DcPrediction += sign != 0 ? -difference : difference;
        return c.DcPrediction;
    }

    /// <summary>F.2.4.2 and G.1.3.2: the AC coefficients from <paramref name="start" /> to <paramref name="end" />, each shifted up by <paramref name="shift" />.</summary>
    private void DecodeAc(JpegComponent c, Span<short> block, int start, int end, int shift)
    {
        var table = c.AcTableId * AcBins;
        var threshold = _conditioning.AcThreshold[c.AcTableId];
        var natural = JpegMarker.Zigzag;
        for (var k = start; k <= end; k++)
        {
            var at = table + 3 * (k - 1);
            if (DecodeBit(ref _acBins[at]) != 0)
                break; // end of block
            while (DecodeBit(ref _acBins[at + 1]) == 0)
            {
                at += 3;
                if (++k > end)
                    throw new ImageDecodeException("JPEG arithmetic-coded block runs past the end of its spectrum.");
            }

            var sign = DecodeBit(ref _fixedHalf);
            at += 2;
            var magnitude = DecodeBit(ref _acBins[at]);
            if (magnitude != 0 && DecodeBit(ref _acBins[at]) != 0)
            {
                magnitude <<= 1;
                at = table + (k <= threshold ? 189 : 217);
                while (DecodeBit(ref _acBins[at]) != 0)
                {
                    if ((magnitude <<= 1) == 0x8000)
                        throw new ImageDecodeException("JPEG arithmetic-coded AC coefficient is wider than 15 bits.");
                    at++;
                }
            }

            var value = MagnitudeBits(_acBins, at + 14, magnitude);
            block[natural[k]] = (short)((sign != 0 ? -value : value) << shift);
        }
    }

    /// <summary>G.1.3.3: one more bit of every coefficient already non-zero, and the ones that become non-zero at this bit.</summary>
    private void RefineAc(JpegComponent c, Span<short> block)
    {
        var table = c.AcTableId * AcBins;
        var natural = JpegMarker.Zigzag;
        var plus = (short)(1 << _scan.ApproximationLow);
        var minus = (short)(-1 << _scan.ApproximationLow);
        var end = _scan.SpectralEnd;

        // The end of block of the earlier stages: past it, a coefficient may be the first of a run to the end.
        var lastNonZero = end;
        while (lastNonZero > 0 && block[natural[lastNonZero]] == 0)
            lastNonZero--;

        for (var k = _scan.SpectralStart; k <= end; k++)
        {
            var at = table + 3 * (k - 1);
            if (k > lastNonZero && DecodeBit(ref _acBins[at]) != 0)
                break;
            while (true)
            {
                ref var coefficient = ref block[natural[k]];
                if (coefficient != 0)
                {
                    if (DecodeBit(ref _acBins[at + 2]) != 0)
                        coefficient += coefficient < 0 ? minus : plus;
                    break;
                }

                if (DecodeBit(ref _acBins[at + 1]) != 0)
                {
                    coefficient = DecodeBit(ref _fixedHalf) != 0 ? minus : plus;
                    break;
                }

                at += 3;
                if (++k > end)
                    throw new ImageDecodeException("JPEG arithmetic-coded refinement runs past the end of its spectrum.");
            }
        }
    }

    // F.24: the bits under the top one of the magnitude, each in its bin, then one added: the coded value is |v| − 1.
    private int MagnitudeBits(byte[] bins, int at, int magnitude)
    {
        var value = magnitude;
        while ((magnitude >>= 1) != 0)
        {
            if (DecodeBit(ref bins[at]) != 0)
                value |= magnitude;
        }

        return value + 1;
    }

    /// <summary>D.2: one binary decision in the context <paramref name="state" />, which the estimate of Table D.2 moves on.</summary>
    private int DecodeBit(ref byte state)
    {
        // D.2.6: renormalise, taking a byte in whenever the shift runs out.
        while (_interval < 0x8000)
        {
            if (--_shift < 0)
            {
                _code = (_code << 8) | NextByte();
                if ((_shift += 8) < 0 && ++_shift == 0)
                    _interval = 0x8000; // the two bytes the coder starts from are in: the interval becomes 0x10000 below.
            }

            _interval <<= 1;
        }

        int sense = state;
        var entry = JpegArithmeticStates.Table[sense & 0x7F];
        var afterLps = entry & 0xFF;
        var afterMps = (entry >> 8) & 0xFF;
        long qe = entry >>> 16;

        // D.2.4 and D.2.5: the decision, the conditional exchange, and the estimate's next state.
        var upper = _interval - qe;
        _interval = upper;
        upper <<= _shift;
        if (_code >= upper)
        {
            _code -= upper;
            if (_interval < qe)
            {
                _interval = qe;
                state = (byte)((sense & 0x80) ^ afterMps);
            }
            else
            {
                _interval = qe;
                state = (byte)((sense & 0x80) ^ afterLps);
                sense ^= 0x80;
            }
        }
        else if (_interval < 0x8000)
        {
            if (_interval < qe)
            {
                state = (byte)((sense & 0x80) ^ afterLps);
                sense ^= 0x80;
            }
            else
            {
                state = (byte)((sense & 0x80) ^ afterMps);
            }
        }

        return sense >> 7;
    }

    // The next byte of the coded data, a stuffed zero removed. A marker ends the data: from there the coder is fed zeros, as D.2.6
    // says, and the position stays on the marker for whoever reads on.
    private byte NextByte()
    {
        if (_atMarker)
            return 0;
        if (_position >= _data.Length)
        {
            _atMarker = true;
            return 0;
        }

        var value = _data[_position++];
        if (value != 0xFF)
            return value;

        var start = _position - 1;
        while (_position < _data.Length && _data[_position] == 0xFF)
            _position++;
        if (_position < _data.Length && _data[_position] == 0)
        {
            _position++;
            return 0xFF;
        }

        _position = start;
        _atMarker = true;
        return 0;
    }

    private void Restart()
    {
        // The coder may have stopped short of the marker, or be on it: either way the next one must be RSTn.
        while (_position < _data.Length - 1 && !(_data[_position] == 0xFF && _data[_position + 1] is not (0x00 or 0xFF)))
            _position++;
        if (_position >= _data.Length - 1 || _data[_position + 1] is < JpegMarker.Rst0 or > JpegMarker.Rst7)
            throw new ImageDecodeException("JPEG restart marker is missing where the restart interval says one should be.");
        _position += 2;
        Reset();
    }

    // T.81 F.1.4.4 and G.1.3: every context of the scan's tables back to state 0, the predictions to zero, and the coder to the
    // start of its data.
    private void Reset()
    {
        foreach (var c in _scan.Components)
        {
            if (!_frame.Progressive || (_scan.SpectralStart == 0 && _scan.ApproximationHigh == 0))
            {
                _dcBins.AsSpan(c.DcTableId * DcBins, DcBins).Clear();
                c.DcPrediction = 0;
            }

            if (!_frame.Progressive || _scan.SpectralStart > 0)
                _acBins.AsSpan(c.AcTableId * AcBins, AcBins).Clear();
        }

        Array.Clear(_dcContext);
        _atMarker = false;
        _code = 0;
        _interval = 0;
        _shift = -16;
    }
}
