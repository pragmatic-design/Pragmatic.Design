// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     libaom's <c>CFL_CTX</c> and <c>cfl.c</c> at 8 bits: the reconstructed luma of a block, subsampled to chroma and kept
///     in eighths, and the chroma prediction that adds its AC part, scaled by the block's alpha, to the DC prediction.
/// </summary>
internal sealed class Av1ChromaFromLuma(int ssx, int ssy)
{
    private const int Line = 32;

    private readonly ushort[] _reconstructed = new ushort[Line * Line];
    private readonly short[] _ac = new short[Line * Line];
    private int _width;
    private int _height;
    private bool _computed;

    /// <summary>
    ///     <c>cfl_store_tx</c>: the luma transform block at <paramref name="row" />, <paramref name="col" /> in 4x4 units of its
    ///     block, read from <paramref name="luma" />. A luma block 4 wide or high shares its chroma with the neighbour before it,
    ///     so the odd one stores after it.
    /// </summary>
    public void Store(ReadOnlySpan<byte> luma, int stride, int row, int col, int txSize, int bsize, int miRow, int miCol)
    {
        if (Av1Blocks.Wide(bsize) == 4 || Av1Blocks.High(bsize) == 4)
        {
            if ((miRow & 1) != 0 && ssy != 0)
                row++;
            if ((miCol & 1) != 0 && ssx != 0)
                col++;
        }

        int width = Av1TxSizes.Wide[txSize], height = Av1TxSizes.High[txSize];
        var storeRow = row << (2 - ssy);
        var storeCol = col << (2 - ssx);
        var storeHeight = height >> ssy;
        var storeWidth = width >> ssx;
        _computed = false;
        if (col == 0 && row == 0)
        {
            _width = storeWidth;
            _height = storeHeight;
        }
        else
        {
            _width = Math.Max(storeCol + storeWidth, _width);
            _height = Math.Max(storeRow + storeHeight, _height);
        }

        var output = _reconstructed.AsSpan(storeRow * Line + storeCol);
        for (var j = 0; j < storeHeight; j++)
        for (var i = 0; i < storeWidth; i++)
        {
            int y = j << ssy, x = i << ssx;
            var top = y * stride + x;
            output[j * Line + i] = (ssx, ssy) switch
            {
                (1, 1) => (ushort)((luma[top] + luma[top + 1] + luma[top + stride] + luma[top + stride + 1]) << 1),
                (1, 0) => (ushort)((luma[top] + luma[top + 1]) << 2),
                _ => (ushort)(luma[top] << 3),
            };
        }
    }

    /// <summary><c>av1_cfl_predict_block</c>: adds the scaled luma AC to the DC prediction already in <paramref name="dst" />.</summary>
    public void Predict(Span<byte> dst, int stride, int txSize, int alphaIndex, int alphaSigns, int plane)
    {
        int width = Av1TxSizes.Wide[txSize], height = Av1TxSizes.High[txSize];
        if (!_computed)
            Compute(width, height);

        var jointSign = alphaSigns + 1;
        var signU = (jointSign * 11) >> 5;
        var sign = plane == 1 ? signU : jointSign - 3 * signU;
        var magnitude = plane == 1 ? alphaIndex >> 4 : alphaIndex & 15;
        var alpha = sign == 0 ? 0 : sign == 2 ? magnitude + 1 : -magnitude - 1;
        for (var j = 0; j < height; j++)
        for (var i = 0; i < width; i++)
        {
            var scaled = alpha * _ac[j * Line + i];
            var rounded = scaled < 0 ? -((-scaled + 32) >> 6) : (scaled + 32) >> 6;
            dst[j * stride + i] = (byte)Math.Clamp(rounded + dst[j * stride + i], 0, 255);
        }
    }

    /// <summary><c>cfl_pad</c> to the transform's size, then <c>subtract_average</c>.</summary>
    private void Compute(int width, int height)
    {
        if (width > _width)
        {
            for (var j = 0; j < _height; j++)
                _reconstructed.AsSpan(j * Line + _width, width - _width).Fill(_reconstructed[j * Line + _width - 1]);
            _width = width;
        }

        if (height > _height)
        {
            for (var j = _height; j < height; j++)
                _reconstructed.AsSpan((_height - 1) * Line, width).CopyTo(_reconstructed.AsSpan(j * Line));
            _height = height;
        }

        var pelsLog2 = System.Numerics.BitOperations.Log2((uint)(width * height));
        var sum = (width * height) >> 1;
        for (var j = 0; j < height; j++)
        for (var i = 0; i < width; i++)
            sum += _reconstructed[j * Line + i];
        var average = sum >> pelsLog2;
        for (var j = 0; j < height; j++)
        for (var i = 0; i < width; i++)
            _ac[j * Line + i] = (short)(_reconstructed[j * Line + i] - average);
        _computed = true;
    }
}
