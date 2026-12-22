// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.IO.Compression;

namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The way from a coded level back to a transform coefficient, as <c>read_coeffs_txb</c> takes it at 8 bits: the level
///     times the DC or AC step of the block's <c>qindex</c>, weighted by the quantizer matrix of the frame's level when the
///     frame uses one, then scaled down for the transforms of more than 256 samples and clamped to what the transforms take.
/// </summary>
internal static class Av1Dequantizer
{
    /// <summary>The matrix level that means no matrix, libaom's <c>NUM_QM_LEVELS - 1</c>.</summary>
    public const int FlatLevel = 15;

    private const int MatrixBits = 5;
    private const int MatrixBlock = 3344;

    /// <summary>Where each transform size's matrix starts in a level's block; the 64-point sizes use their 32-point one.</summary>
    private static ReadOnlySpan<short> MatrixOffset =>
        [0, 16, 80, 336, 336, 1360, 1392, 1424, 1552, 1680, 2192, 336, 336, 2704, 2768, 2832, 3088, 1680, 2192];

    // libaom's iwt_matrix_ref, written by scripts/av1-references/gen-qm.c: levels 0 to 14, luma then chroma.
    private static readonly Lazy<byte[]> Matrices = new(Load);

    public static int DcStep(int qIndex, int delta) => Av1Quantizer.DcStep(Math.Clamp(qIndex + delta, 0, 255));

    public static int AcStep(int qIndex, int delta) => Av1Quantizer.AcStep(Math.Clamp(qIndex + delta, 0, 255));

    /// <summary>
    ///     <c>av1_get_iqmatrix</c>: the weights of <paramref name="txSize" /> at <paramref name="level" />, empty when the level
    ///     is flat or the transform is not a two-dimensional one, which libaom never weights.
    /// </summary>
    public static ReadOnlySpan<byte> Matrix(int level, int plane, int txSize, int txType)
    {
        // IDTX is type 9; it and every type after it are one-dimensional or identity.
        if (level >= FlatLevel || txType >= 9)
            return [];
        var coded = Av1TxSizes.Adjusted(txSize);
        var start = (level * 2 + (plane > 0 ? 1 : 0)) * MatrixBlock + MatrixOffset[coded];
        return Matrices.Value.AsSpan(start, Av1TxSizes.Wide[coded] * Av1TxSizes.High[coded]);
    }

    /// <summary>
    ///     One coefficient: <paramref name="level" /> at coded position <paramref name="position" />, with libaom's masks that
    ///     keep a malformed level from overflowing, its <c>av1_get_tx_scale</c> shift, and the clamp to 15 bits plus sign.
    /// </summary>
    public static int Coefficient(int level, bool negative, int position, int dcStep, int acStep, ReadOnlySpan<byte> matrix, int txSize)
    {
        var step = position == 0 ? dcStep : acStep;
        if (!matrix.IsEmpty)
            step = (matrix[position] * step + (1 << (MatrixBits - 1))) >> MatrixBits;
        var pixels = Av1TxSizes.Wide[txSize] * Av1TxSizes.High[txSize];
        var shift = (pixels > 256 ? 1 : 0) + (pixels > 1024 ? 1 : 0);
        var value = (int)(((long)(level & 0xfffff) * step) & 0xffffff) >> shift;
        if (negative)
            value = -value;
        return Math.Clamp(value, -(1 << 15), (1 << 15) - 1);
    }

    private static byte[] Load()
    {
        using var stream = typeof(Av1Dequantizer).Assembly.GetManifestResourceStream("Pragmatic.Imaging.Codecs.Av1.QuantizerMatrices.bin.gz")
            ?? throw new InvalidOperationException("The AV1 quantizer matrices are missing from the assembly.");
        using var inflated = new GZipStream(stream, CompressionMode.Decompress);
        var matrices = new byte[(FlatLevel * 2) * MatrixBlock];
        inflated.ReadExactly(matrices);
        return matrices;
    }
}
