// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The CDFs a tile adapts as it is read: libaom's <c>FRAME_CONTEXT</c>, the intra and intra block copy part, in one
///     buffer laid out as <see cref="Av1DefaultCdfTables" /> generates it. Each accessor indexes the C array it is named
///     after and answers its CDF slot.
/// </summary>
internal sealed partial class Av1CdfContext
{
    private const int Partition0 = 0;
    private const int KfYMode0 = Partition0 + Av1DefaultCdfTables.PartitionLength;
    private const int AngleDelta0 = KfYMode0 + Av1DefaultCdfTables.KfYModeLength;
    private const int UvMode0 = AngleDelta0 + Av1DefaultCdfTables.AngleDeltaLength;
    private const int CflSign0 = UvMode0 + Av1DefaultCdfTables.UvModeLength;
    private const int CflAlpha0 = CflSign0 + Av1DefaultCdfTables.CflSignLength;
    private const int Skip0 = CflAlpha0 + Av1DefaultCdfTables.CflAlphaLength;
    private const int IntraBc0 = Skip0 + Av1DefaultCdfTables.SkipLength;
    private const int SegmentId0 = IntraBc0 + Av1DefaultCdfTables.IntraBcLength;
    private const int FilterIntra0 = SegmentId0 + Av1DefaultCdfTables.SpatialSegmentIdLength;
    private const int FilterIntraMode0 = FilterIntra0 + Av1DefaultCdfTables.FilterIntraLength;
    private const int PaletteYSize0 = FilterIntraMode0 + Av1DefaultCdfTables.FilterIntraModeLength;
    private const int PaletteUvSize0 = PaletteYSize0 + Av1DefaultCdfTables.PaletteYSizeLength;
    private const int PaletteYColor0 = PaletteUvSize0 + Av1DefaultCdfTables.PaletteUvSizeLength;
    private const int PaletteUvColor0 = PaletteYColor0 + Av1DefaultCdfTables.PaletteYColorLength;
    private const int PaletteYMode0 = PaletteUvColor0 + Av1DefaultCdfTables.PaletteUvColorLength;
    private const int PaletteUvMode0 = PaletteYMode0 + Av1DefaultCdfTables.PaletteYModeLength;
    private const int TxSize0 = PaletteUvMode0 + Av1DefaultCdfTables.PaletteUvModeLength;
    private const int TxfmSplit0 = TxSize0 + Av1DefaultCdfTables.TxSizeLength;
    private const int DeltaQ0 = TxfmSplit0 + Av1DefaultCdfTables.TxfmSplitLength;
    private const int DeltaLfMulti0 = DeltaQ0 + Av1DefaultCdfTables.DeltaQLength;
    private const int DeltaLf0 = DeltaLfMulti0 + Av1DefaultCdfTables.DeltaLfMultiLength;
    private const int IntraExtTx0 = DeltaLf0 + Av1DefaultCdfTables.DeltaLfLength;
    private const int InterExtTx0 = IntraExtTx0 + Av1DefaultCdfTables.IntraExtTxLength;
    private const int SwitchableRestore0 = InterExtTx0 + Av1DefaultCdfTables.InterExtTxLength;
    private const int WienerRestore0 = SwitchableRestore0 + Av1DefaultCdfTables.SwitchableRestoreLength;
    private const int SgrprojRestore0 = WienerRestore0 + Av1DefaultCdfTables.WienerRestoreLength;
    private const int Dv0 = SgrprojRestore0 + Av1DefaultCdfTables.SgrprojRestoreLength;
    private const int TxbSkip0 = Dv0 + Av1DefaultCdfTables.DvLength;
    private const int EobExtra0 = TxbSkip0 + Av1DefaultCdfTables.TxbSkipQ0Length;
    private const int DcSign0 = EobExtra0 + Av1DefaultCdfTables.EobExtraQ0Length;
    private const int EobPt160 = DcSign0 + Av1DefaultCdfTables.DcSignQ0Length;
    private const int EobPt320 = EobPt160 + Av1DefaultCdfTables.EobPt16Q0Length;
    private const int EobPt640 = EobPt320 + Av1DefaultCdfTables.EobPt32Q0Length;
    private const int EobPt1280 = EobPt640 + Av1DefaultCdfTables.EobPt64Q0Length;
    private const int EobPt2560 = EobPt1280 + Av1DefaultCdfTables.EobPt128Q0Length;
    private const int EobPt5120 = EobPt2560 + Av1DefaultCdfTables.EobPt256Q0Length;
    private const int EobPt10240 = EobPt5120 + Av1DefaultCdfTables.EobPt512Q0Length;
    private const int CoeffBaseEob0 = EobPt10240 + Av1DefaultCdfTables.EobPt1024Q0Length;
    private const int CoeffBase0 = CoeffBaseEob0 + Av1DefaultCdfTables.CoeffBaseEobQ0Length;
    private const int CoeffBr0 = CoeffBase0 + Av1DefaultCdfTables.CoeffBaseQ0Length;
    private const int Size = CoeffBr0 + Av1DefaultCdfTables.CoeffBrQ0Length;

    private readonly ushort[] _cells = new ushort[Size];

    /// <summary>Sets every CDF to libaom's default for a frame of <paramref name="baseQIndex" />.</summary>
    public void Reset(int baseQIndex)
    {
        var c = _cells.AsSpan();
        Av1DefaultCdfTables.Partition.CopyTo(c[Partition0..]);
        Av1DefaultCdfTables.KfYMode.CopyTo(c[KfYMode0..]);
        Av1DefaultCdfTables.AngleDelta.CopyTo(c[AngleDelta0..]);
        Av1DefaultCdfTables.UvMode.CopyTo(c[UvMode0..]);
        Av1DefaultCdfTables.CflSign.CopyTo(c[CflSign0..]);
        Av1DefaultCdfTables.CflAlpha.CopyTo(c[CflAlpha0..]);
        Av1DefaultCdfTables.Skip.CopyTo(c[Skip0..]);
        Av1DefaultCdfTables.IntraBc.CopyTo(c[IntraBc0..]);
        Av1DefaultCdfTables.SpatialSegmentId.CopyTo(c[SegmentId0..]);
        Av1DefaultCdfTables.FilterIntra.CopyTo(c[FilterIntra0..]);
        Av1DefaultCdfTables.FilterIntraMode.CopyTo(c[FilterIntraMode0..]);
        Av1DefaultCdfTables.PaletteYSize.CopyTo(c[PaletteYSize0..]);
        Av1DefaultCdfTables.PaletteUvSize.CopyTo(c[PaletteUvSize0..]);
        Av1DefaultCdfTables.PaletteYColor.CopyTo(c[PaletteYColor0..]);
        Av1DefaultCdfTables.PaletteUvColor.CopyTo(c[PaletteUvColor0..]);
        Av1DefaultCdfTables.PaletteYMode.CopyTo(c[PaletteYMode0..]);
        Av1DefaultCdfTables.PaletteUvMode.CopyTo(c[PaletteUvMode0..]);
        Av1DefaultCdfTables.TxSize.CopyTo(c[TxSize0..]);
        Av1DefaultCdfTables.TxfmSplit.CopyTo(c[TxfmSplit0..]);
        Av1DefaultCdfTables.DeltaQ.CopyTo(c[DeltaQ0..]);
        Av1DefaultCdfTables.DeltaLfMulti.CopyTo(c[DeltaLfMulti0..]);
        Av1DefaultCdfTables.DeltaLf.CopyTo(c[DeltaLf0..]);
        Av1DefaultCdfTables.IntraExtTx.CopyTo(c[IntraExtTx0..]);
        Av1DefaultCdfTables.InterExtTx.CopyTo(c[InterExtTx0..]);
        Av1DefaultCdfTables.SwitchableRestore.CopyTo(c[SwitchableRestore0..]);
        Av1DefaultCdfTables.WienerRestore.CopyTo(c[WienerRestore0..]);
        Av1DefaultCdfTables.SgrprojRestore.CopyTo(c[SgrprojRestore0..]);
        Av1DefaultCdfTables.Dv.CopyTo(c[Dv0..]);
        ResetCoefficients(c, baseQIndex <= 20 ? 0 : baseQIndex <= 60 ? 1 : baseQIndex <= 120 ? 2 : 3);
    }

    public Span<ushort> Partition(int context) => Slot(Partition0, context, 11);

    public Span<ushort> KfYMode(int above, int left) => Slot(KfYMode0, above * 5 + left, 14);

    public Span<ushort> AngleDelta(int directionalMode) => Slot(AngleDelta0, directionalMode, 8);

    public Span<ushort> UvMode(int cflAllowed, int yMode) => Slot(UvMode0, cflAllowed * 13 + yMode, 15);

    public Span<ushort> CflSign() => Slot(CflSign0, 0, 9);

    public Span<ushort> CflAlpha(int context) => Slot(CflAlpha0, context, 17);

    public Span<ushort> Skip(int context) => Slot(Skip0, context, 3);

    public Span<ushort> IntraBc() => Slot(IntraBc0, 0, 3);

    public Span<ushort> SegmentId(int context) => Slot(SegmentId0, context, 9);

    public Span<ushort> FilterIntra(int blockSize) => Slot(FilterIntra0, blockSize, 3);

    public Span<ushort> FilterIntraMode() => Slot(FilterIntraMode0, 0, 6);

    public Span<ushort> PaletteSize(int plane, int blockContext) =>
        Slot(plane == 0 ? PaletteYSize0 : PaletteUvSize0, blockContext, 8);

    public Span<ushort> PaletteColor(int plane, int size, int context) =>
        Slot(plane == 0 ? PaletteYColor0 : PaletteUvColor0, (size - 2) * 5 + context, 9);

    public Span<ushort> PaletteYMode(int blockContext, int context) => Slot(PaletteYMode0, blockContext * 3 + context, 3);

    public Span<ushort> PaletteUvMode(int context) => Slot(PaletteUvMode0, context, 3);

    public Span<ushort> TxSize(int category, int context) => Slot(TxSize0, category * 3 + context, 4);

    public Span<ushort> TxfmSplit(int context) => Slot(TxfmSplit0, context, 3);

    public Span<ushort> DeltaQ() => Slot(DeltaQ0, 0, 5);

    public Span<ushort> DeltaLfMulti(int index) => Slot(DeltaLfMulti0, index, 5);

    public Span<ushort> DeltaLf() => Slot(DeltaLf0, 0, 5);

    public Span<ushort> IntraExtTx(int set, int squareSize, int mode) =>
        Slot(IntraExtTx0, (set * 4 + squareSize) * 13 + mode, 17);

    public Span<ushort> InterExtTx(int set, int squareSize) => Slot(InterExtTx0, set * 4 + squareSize, 17);

    public Span<ushort> SwitchableRestore() => Slot(SwitchableRestore0, 0, 4);

    public Span<ushort> WienerRestore() => Slot(WienerRestore0, 0, 3);

    public Span<ushort> SgrprojRestore() => Slot(SgrprojRestore0, 0, 3);

    private Span<ushort> Slot(int table, int index, int size) => _cells.AsSpan(table + index * size, size);
}
