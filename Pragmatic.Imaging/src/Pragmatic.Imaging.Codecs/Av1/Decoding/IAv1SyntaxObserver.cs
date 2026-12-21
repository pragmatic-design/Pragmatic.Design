namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     Told each syntax element as the decoder reads it, in the order libaom reads them: what the tests compare with
///     libaom's own record of the same stream, and what reconstruction will consume.
/// </summary>
internal interface IAv1SyntaxObserver
{
    void Headers(Av1SequenceHeader sequence, Av1FrameHeader frame);

    /// <summary>
    ///     A loop restoration unit: <paramref name="type" /> 0 none, 1 Wiener with the three outer taps of the vertical
    ///     then the horizontal filter in <paramref name="coefficients" />, 2 self-guided with the parameter set and the
    ///     two projection coefficients.
    /// </summary>
    void Restoration(int plane, int unit, int type, ReadOnlySpan<int> coefficients);

    /// <summary>The CDEF strength index of the 64x64 unit whose first 4x4 unit is at <paramref name="miRow" />, <paramref name="miCol" />.</summary>
    void Cdef(int miRow, int miCol, int strength);

    /// <summary>
    ///     A palette's colour indices: <paramref name="rows" /> by <paramref name="cols" /> inside the frame, in a map
    ///     <paramref name="stride" /> wide.
    /// </summary>
    void ColorMap(int plane, int rows, int cols, ReadOnlySpan<byte> map, int stride);

    /// <summary>
    ///     A block's mode info, once its transform size is known. <paramref name="deltaLf" /> holds the loop filter deltas
    ///     in force when the frame codes them: one from the base level, or one per filter.
    /// </summary>
    void Block(int miRow, int miCol, Av1ModeInfo block, bool chromaReference, ReadOnlySpan<int> deltaLf);

    /// <summary>
    ///     A transform block at <paramref name="row" />, <paramref name="col" /> in 4x4 units of its plane within the block.
    ///     An empty one has <paramref name="eob" /> 0 and no type; otherwise each non-zero level, signed, by scan index.
    /// </summary>
    void TransformBlock(
        int plane, int row, int col, int txSize, int txType, int eob, ReadOnlySpan<int> scanIndices,
        ReadOnlySpan<int> levels);
}
