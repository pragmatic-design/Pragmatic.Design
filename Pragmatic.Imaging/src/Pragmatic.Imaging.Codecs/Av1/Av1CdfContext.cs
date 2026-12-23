namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The CDFs one tile adapts as it codes: a copy of the specification's defaults, the coefficient ones those of the
///     frame's quantizer bucket (<c>get_qctx</c>), each reached by the context its syntax element selects.
/// </summary>
internal sealed class Av1CdfContext
{
    private const int KfYModeAt = 0;
    private const int UvModeAt = KfYModeAt + (5 * 5 * 13);
    private const int AngleDeltaAt = UvModeAt + (13 * 14);
    private const int PartitionW8At = AngleDeltaAt + (8 * 7);
    private const int PartitionAt = PartitionW8At + (4 * 4);
    private const int SkipAt = PartitionAt + (12 * 10);
    private const int IntraTxAt = SkipAt + (3 * 2);
    private const int TxDepth8At = IntraTxAt + (4 * 13 * 5);
    private const int TxDepthAt = TxDepth8At + (3 * 2);
    private const int SegmentIdAt = TxDepthAt + (3 * 3 * 3);
    private const int CflSignAt = SegmentIdAt + (3 * 8);
    private const int CflAlphaAt = CflSignAt + 8;
    private const int DcSignAt = CflAlphaAt + (6 * 16);
    private const int TxbSkipAt = DcSignAt + DcSignLength;
    private const int EobExtraAt = TxbSkipAt + TxbSkipLength;
    private const int EobPt16At = EobExtraAt + EobExtraLength;
    private const int EobPt64At = EobPt16At + EobPt16Length;
    private const int EobPt256At = EobPt64At + EobPt64Length;
    private const int EobPt1024At = EobPt256At + EobPt256Length;
    private const int CoeffBaseEobAt = EobPt1024At + EobPt1024Length;
    private const int CoeffBaseAt = CoeffBaseEobAt + CoeffBaseEobLength;
    private const int CoeffBrAt = CoeffBaseAt + CoeffBaseLength;
    private const int SwitchableRestoreAt = CoeffBrAt + CoeffBrLength;
    private const int WienerRestoreAt = SwitchableRestoreAt + 3;
    private const int SgrprojRestoreAt = WienerRestoreAt + 2;
    private const int Length = SgrprojRestoreAt + 2;

    private const int DcSignLength = 2 * 3 * 2;
    // The coefficient tables of one quantizer bucket; those indexed by transform size hold 4×4 to 32×32.
    private const int TransformSizes = 4;
    private const int TxbSkipLength = TransformSizes * 13 * 2;
    private const int EobExtraLength = TransformSizes * 2 * 9 * 2;
    private const int EobPt16Length = 2 * 2 * 5;
    private const int EobPt64Length = 2 * 2 * 7;
    private const int EobPt256Length = 2 * 2 * 9;
    private const int EobPt1024Length = 2 * 2 * 11;
    private const int CoeffBaseEobLength = TransformSizes * 2 * 4 * 3;
    private const int CoeffBaseLength = TransformSizes * 2 * 42 * 4;
    private const int CoeffBrLength = TransformSizes * 2 * 21 * 4;

    private readonly ushort[] _cdfs = new ushort[Length];

    /// <summary>Every CDF back to its default, the coefficient ones those of <paramref name="baseQIndex" />'s bucket.</summary>
    public void Reset(int baseQIndex)
    {
        var q = baseQIndex <= 20 ? 0 : baseQIndex <= 60 ? 1 : baseQIndex <= 120 ? 2 : 3;
        var all = _cdfs.AsSpan();
        Av1DefaultCdfs.KfYMode.CopyTo(all[KfYModeAt..]);
        Av1DefaultCdfs.UvModeCfl.CopyTo(all[UvModeAt..]);
        Av1DefaultCdfs.AngleDelta.CopyTo(all[AngleDeltaAt..]);
        Av1DefaultCdfs.PartitionW8.CopyTo(all[PartitionW8At..]);
        Av1DefaultCdfs.Partition.CopyTo(all[PartitionAt..]);
        Av1DefaultCdfs.Skip.CopyTo(all[SkipAt..]);
        Av1DefaultCdfs.IntraTxSet2.CopyTo(all[IntraTxAt..]);
        Av1DefaultCdfs.TxDepth8.CopyTo(all[TxDepth8At..]);
        Av1DefaultCdfs.TxDepth.CopyTo(all[TxDepthAt..]);
        Av1DefaultCdfs.SegmentId.CopyTo(all[SegmentIdAt..]);
        Av1DefaultCdfs.CflSign.CopyTo(all[CflSignAt..]);
        Av1DefaultCdfs.CflAlpha.CopyTo(all[CflAlphaAt..]);
        Av1DefaultCdfs.DcSign.Slice(q * DcSignLength, DcSignLength).CopyTo(all[DcSignAt..]);
        Av1DefaultCdfs.TxbSkip.Slice(q * TxbSkipLength, TxbSkipLength).CopyTo(all[TxbSkipAt..]);
        Av1DefaultCdfs.EobExtra.Slice(q * EobExtraLength, EobExtraLength).CopyTo(all[EobExtraAt..]);
        Av1DefaultCdfs.EobPt16.Slice(q * EobPt16Length, EobPt16Length).CopyTo(all[EobPt16At..]);
        Av1DefaultCdfs.EobPt64.Slice(q * EobPt64Length, EobPt64Length).CopyTo(all[EobPt64At..]);
        Av1DefaultCdfs.EobPt256.Slice(q * EobPt256Length, EobPt256Length).CopyTo(all[EobPt256At..]);
        Av1DefaultCdfs.EobPt1024.Slice(q * EobPt1024Length, EobPt1024Length).CopyTo(all[EobPt1024At..]);
        Av1DefaultCdfs.CoeffBaseEob.Slice(q * CoeffBaseEobLength, CoeffBaseEobLength).CopyTo(all[CoeffBaseEobAt..]);
        Av1DefaultCdfs.CoeffBase.Slice(q * CoeffBaseLength, CoeffBaseLength).CopyTo(all[CoeffBaseAt..]);
        Av1DefaultCdfs.CoeffBr.Slice(q * CoeffBrLength, CoeffBrLength).CopyTo(all[CoeffBrAt..]);
        ResetRestoration();
    }

    /// <summary>
    ///     The loop restoration CDFs back to their defaults, the decoder's tables less their terminating zero: a tile writes
    ///     its restoration symbols after the others are kept (<see cref="Av1SymbolRecord" />), and they adapt apart.
    /// </summary>
    public void ResetRestoration()
    {
        var all = _cdfs.AsSpan();
        Decoding.Av1DefaultCdfTables.SwitchableRestore[..2].CopyTo(all[SwitchableRestoreAt..]);
        all[SwitchableRestoreAt + 2] = 0;
        Decoding.Av1DefaultCdfTables.WienerRestore[..1].CopyTo(all[WienerRestoreAt..]);
        all[WienerRestoreAt + 1] = 0;
        Decoding.Av1DefaultCdfTables.SgrprojRestore[..1].CopyTo(all[SgrprojRestoreAt..]);
        all[SgrprojRestoreAt + 1] = 0;
    }

    /// <summary><c>switchable_restore</c>: none, Wiener or self-guided.</summary>
    public Span<ushort> SwitchableRestore() => Cdf(SwitchableRestoreAt, 3);

    /// <summary><c>use_wiener</c>.</summary>
    public Span<ushort> WienerRestore() => Cdf(WienerRestoreAt, 2);

    /// <summary><c>use_sgrproj</c>.</summary>
    public Span<ushort> SgrprojRestore() => Cdf(SgrprojRestoreAt, 2);

    /// <summary><c>intra_frame_y_mode</c>, by the contexts of the modes above and to the left.</summary>
    public Span<ushort> KfYMode(int aboveContext, int leftContext) => Cdf(KfYModeAt + (((aboveContext * 5) + leftContext) * 13), 13);

    /// <summary><c>uv_mode</c> where chroma from luma is allowed, by the block's luma mode.</summary>
    public Span<ushort> UvMode(int yMode) => Cdf(UvModeAt + (yMode * 14), 14);

    /// <summary><c>angle_delta_y</c> or <c>angle_delta_uv</c>, by the directional mode, <c>V_PRED</c> first.</summary>
    public Span<ushort> AngleDelta(int directional) => Cdf(AngleDeltaAt + (directional * 7), 7);

    /// <summary><c>partition</c> of an 8×8 block (four types), by its context.</summary>
    public Span<ushort> PartitionW8(int context) => Cdf(PartitionW8At + (context * 4), 4);

    /// <summary><c>partition</c> of a 16×16, 32×32 or 64×64 block (<paramref name="level" /> 0, 1 or 2), by its context.</summary>
    public Span<ushort> Partition(int level, int context) => Cdf(PartitionAt + ((((level * 4) + context)) * 10), 10);

    public Span<ushort> Skip(int context) => Cdf(SkipAt + (context * 2), 2);

    /// <summary><c>intra_tx_type</c> in the reduced intra set (<c>TX_SET_INTRA_2</c>), by square size and intra mode.</summary>
    public Span<ushort> IntraTx(int squareSize, int mode) => Cdf(IntraTxAt + (((squareSize * 13) + mode) * 5), 5);

    /// <summary>
    ///     <c>tx_depth</c> of an intra block <paramref name="n" /> samples wide, by its context: two depths for an 8×8
    ///     block, three for a larger one.
    /// </summary>
    public Span<ushort> TxDepth(int n, int context) => n == 8
        ? Cdf(TxDepth8At + (context * 2), 2)
        : Cdf(TxDepthAt + ((((System.Numerics.BitOperations.Log2((uint)n) - 4) * 3) + context) * 3), 3);

    /// <summary><c>segment_id</c>, by how many of the three neighbours' segments agree.</summary>
    public Span<ushort> SegmentId(int context) => Cdf(SegmentIdAt + (context * 8), 8);

    /// <summary><c>cfl_alpha_signs</c>: the joint sign of the two alphas, both zero excluded.</summary>
    public Span<ushort> CflSign() => Cdf(CflSignAt, 8);

    /// <summary><c>cfl_alpha_u</c> or <c>cfl_alpha_v</c>, by the context the two signs give.</summary>
    public Span<ushort> CflAlpha(int context) => Cdf(CflAlphaAt + (context * 16), 16);

    public Span<ushort> DcSign(int planeType, int context) => Cdf(DcSignAt + (((planeType * 3) + context) * 2), 2);

    /// <summary><c>all_zero</c>, by transform size (0 for 4×4 to 3 for 32×32) and context.</summary>
    public Span<ushort> TxbSkip(int txSize, int context) => Cdf(TxbSkipAt + (((txSize * 13) + context) * 2), 2);

    public Span<ushort> EobExtra(int txSize, int planeType, int context) =>
        Cdf(EobExtraAt + (((((txSize * 2) + planeType) * 9) + context) * 2), 2);

    /// <summary><c>eob_pt_16</c>, by plane type and context (0 for a two-dimensional transform class).</summary>
    public Span<ushort> EobPt16(int planeType, int context) => Cdf(EobPt16At + (((planeType * 2) + context) * 5), 5);

    public Span<ushort> EobPt64(int planeType, int context) => Cdf(EobPt64At + (((planeType * 2) + context) * 7), 7);

    public Span<ushort> EobPt256(int planeType, int context) => Cdf(EobPt256At + (((planeType * 2) + context) * 9), 9);

    public Span<ushort> EobPt1024(int planeType, int context) => Cdf(EobPt1024At + (((planeType * 2) + context) * 11), 11);

    /// <summary>
    ///     The end-of-block CDF of an <paramref name="n" />-square transform: <c>eob_pt_16</c>, <c>_64</c>, <c>_256</c> or
    ///     <c>_1024</c>, context 0 for the two-dimensional transform class.
    /// </summary>
    public Span<ushort> EobPt(int n, int planeType) => n switch
    {
        4 => EobPt16(planeType, 0),
        8 => EobPt64(planeType, 0),
        16 => EobPt256(planeType, 0),
        _ => EobPt1024(planeType, 0),
    };

    public Span<ushort> CoeffBaseEob(int txSize, int planeType, int context) =>
        Cdf(CoeffBaseEobAt + (((((txSize * 2) + planeType) * 4) + context) * 3), 3);

    public Span<ushort> CoeffBase(int txSize, int planeType, int context) =>
        Cdf(CoeffBaseAt + (((((txSize * 2) + planeType) * 42) + context) * 4), 4);

    public Span<ushort> CoeffBr(int txSize, int planeType, int context) =>
        Cdf(CoeffBrAt + (((((txSize * 2) + planeType) * 21) + context) * 4), 4);

    private Span<ushort> Cdf(int at, int symbols) => _cdfs.AsSpan(at, symbols);
}
