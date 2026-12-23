using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Av1;

internal sealed partial class Av1TileEncoder
{
    // UV_CFL_PRED: chroma predicted as its DC plus a multiple of the block's reconstructed luma (chroma from luma).
    private const int UvCfl = 13;

    // An alpha counts eighths, from -16 to 16: CFL_ALPHABET_SIZE magnitudes on either side of zero.
    private const int MostCflAlpha = 16;

    // The chroma prediction of a chroma-from-luma block: each plane's DC prediction, then the alpha the source asks for
    // added to it, the alphas returned for the block to code. The luma must already be reconstructed: the decoder reads
    // it as this does.
    private (int AlphaU, int AlphaV) PredictCfl(
        int x, int y, int half, bool haveAbove, bool haveLeft, Span<byte> predictionU, Span<byte> predictionV)
    {
        var chromaStride = _source.ChromaWidth;
        Av1IntraPredictor.Predict(Av1IntraPredictor.Dc, _recon.U, chromaStride, x >> 1, y >> 1, half, haveAbove, haveLeft, false, predictionU);
        Av1IntraPredictor.Predict(Av1IntraPredictor.Dc, _recon.V, chromaStride, x >> 1, y >> 1, half, haveAbove, haveLeft, false, predictionV);
        Span<int> lumaAc = stackalloc int[half * half];
        LumaAc(x, y, half, lumaAc);
        var fitU = CflFit(_source.U, chromaStride, x >> 1, y >> 1, half, predictionU[0], lumaAc);
        var fitV = CflFit(_source.V, chromaStride, x >> 1, y >> 1, half, predictionV[0], lumaAc);
        var alphaU = Math.Clamp((int)Math.Round(fitU), -MostCflAlpha, MostCflAlpha);
        var alphaV = Math.Clamp((int)Math.Round(fitV), -MostCflAlpha, MostCflAlpha);

        // Both alphas zero is not a sign the syntax can carry: the plane that leans further keeps the smallest step.
        if (alphaU == 0 && alphaV == 0)
        {
            if (Math.Abs(fitU) >= Math.Abs(fitV))
                alphaU = fitU < 0 ? -1 : 1;
            else
                alphaV = fitV < 0 ? -1 : 1;
        }

        AddCfl(predictionU, alphaU, lumaAc);
        AddCfl(predictionV, alphaV, lumaAc);
        return (alphaU, alphaV);
    }

    // The block's reconstructed luma averaged down to chroma and scaled to eighths, less its mean: the CflSubsample and
    // average steps of predict_chroma_from_luma for 4:2:0, every sample inside the block.
    private void LumaAc(int x, int y, int half, Span<int> ac)
    {
        var stride = _source.LumaWidth;
        var luma = _recon.Y;
        var sum = 0;
        for (var i = 0; i < half; i++)
        {
            var row = ((y + (2 * i)) * stride) + x;
            for (var j = 0; j < half; j++)
            {
                var at = row + (2 * j);
                var value = (luma[at] + luma[at + 1] + luma[at + stride] + luma[at + stride + 1]) << 1;
                ac[(i * half) + j] = value;
                sum += value;
            }
        }

        var shift = 2 * BitOperations.Log2((uint)half);
        var average = (sum + (1 << (shift - 1))) >> shift;
        for (var i = 0; i < ac.Length; i++)
            ac[i] -= average;
    }

    // The alpha, unrounded, that brings dc plus alpha times the luma AC nearest the source by least squares: the decoder
    // adds Round2Signed(alpha * ac, 6), so alpha is 64 times the slope.
    private static double CflFit(byte[] source, int stride, int x, int y, int n, int dc, ReadOnlySpan<int> ac)
    {
        long cross = 0;
        long energy = 0;
        for (var row = 0; row < n; row++)
        {
            var from = source.AsSpan(((y + row) * stride) + x, n);
            var lumaRow = ac.Slice(row * n, n);
            for (var col = 0; col < n; col++)
            {
                cross += (long)lumaRow[col] * (from[col] - dc);
                energy += (long)lumaRow[col] * lumaRow[col];
            }
        }

        return energy == 0 ? 0 : 64.0 * cross / energy;
    }

    // The DC prediction plus Round2Signed(alpha * ac, 6), clipped to the sample range.
    private static void AddCfl(Span<byte> prediction, int alpha, ReadOnlySpan<int> ac)
    {
        if (alpha == 0)
            return;
        for (var i = 0; i < prediction.Length; i++)
        {
            var scaled = alpha * ac[i];
            var delta = scaled >= 0 ? (scaled + 32) >> 6 : -((-scaled + 32) >> 6);
            prediction[i] = (byte)Math.Clamp(prediction[i] + delta, 0, 255);
        }
    }

    // read_cfl_alphas(): the joint sign, then the magnitude of each alpha that is not zero, in the context of both signs.
    private void WriteCflAlphas<TSink>(ref TSink sink, int alphaU, int alphaV)
        where TSink : IAv1SymbolSink
    {
        var signU = CflSign(alphaU);
        var signV = CflSign(alphaV);
        sink.Symbol((signU * 3) + signV - 1, _cdfs.CflSign());
        if (signU != 0)
            sink.Symbol(Math.Abs(alphaU) - 1, _cdfs.CflAlpha(((signU - 1) * 3) + signV));
        if (signV != 0)
            sink.Symbol(Math.Abs(alphaV) - 1, _cdfs.CflAlpha(((signV - 1) * 3) + signU));
    }

    // CFL_SIGN_ZERO, CFL_SIGN_NEG or CFL_SIGN_POS.
    private static int CflSign(int alpha) => alpha == 0 ? 0 : alpha < 0 ? 1 : 2;
}
