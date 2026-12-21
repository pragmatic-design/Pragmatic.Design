// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>The coefficient CDFs, whose defaults depend on the frame's quantizer, and the intra block copy vector CDFs.</summary>
internal sealed partial class Av1CdfContext
{
    // nmv_context: joints, then two components of classes, class0_fp[2], fp, sign, class0_hp, hp, class0, bits[10].
    private const int DvComponentSize = 12 + 2 * 5 + 5 + 3 + 3 + 3 + 3 + 10 * 3;

    public Span<ushort> TxbSkip(int txSize, int context) => Slot(TxbSkip0, txSize * 13 + context, 3);

    public Span<ushort> EobExtra(int txSize, int planeType, int context) =>
        Slot(EobExtra0, (txSize * 2 + planeType) * 9 + context, 3);

    public Span<ushort> DcSign(int planeType, int context) => Slot(DcSign0, planeType * 3 + context, 3);

    /// <summary>The end-of-block group CDF for a transform of <c>16 &lt;&lt; <paramref name="log2Minus4" /></c> coefficients.</summary>
    public Span<ushort> EobPt(int log2Minus4, int planeType, int oneDimensional)
    {
        var size = log2Minus4 + 6;
        var table = log2Minus4 switch
        {
            0 => EobPt160,
            1 => EobPt320,
            2 => EobPt640,
            3 => EobPt1280,
            4 => EobPt2560,
            5 => EobPt5120,
            _ => EobPt10240,
        };
        return Slot(table, planeType * 2 + oneDimensional, size);
    }

    public Span<ushort> CoeffBaseEob(int txSize, int planeType, int context) =>
        Slot(CoeffBaseEob0, (txSize * 2 + planeType) * 4 + context, 4);

    public Span<ushort> CoeffBase(int txSize, int planeType, int context) =>
        Slot(CoeffBase0, (txSize * 2 + planeType) * 42 + context, 5);

    public Span<ushort> CoeffBr(int txSize, int planeType, int context) =>
        Slot(CoeffBr0, (txSize * 2 + planeType) * 21 + context, 5);

    public Span<ushort> DvJoints() => Slot(Dv0, 0, 5);

    public Span<ushort> DvClasses(int component) => _cells.AsSpan(DvComponent(component), 12);

    public Span<ushort> DvClass0Fraction(int component, int class0) =>
        _cells.AsSpan(DvComponent(component) + 12 + class0 * 5, 5);

    public Span<ushort> DvFraction(int component) => _cells.AsSpan(DvComponent(component) + 22, 5);

    public Span<ushort> DvSign(int component) => _cells.AsSpan(DvComponent(component) + 27, 3);

    public Span<ushort> DvClass0HighPrecision(int component) => _cells.AsSpan(DvComponent(component) + 30, 3);

    public Span<ushort> DvHighPrecision(int component) => _cells.AsSpan(DvComponent(component) + 33, 3);

    public Span<ushort> DvClass0(int component) => _cells.AsSpan(DvComponent(component) + 36, 3);

    public Span<ushort> DvBits(int component, int bit) => _cells.AsSpan(DvComponent(component) + 39 + bit * 3, 3);

    private static int DvComponent(int component) => Dv0 + 5 + component * DvComponentSize;

    private static void ResetCoefficients(Span<ushort> c, int bucket)
    {
        switch (bucket)
        {
            case 0:
                Copy(c, Av1DefaultCdfTables.TxbSkipQ0, Av1DefaultCdfTables.EobExtraQ0, Av1DefaultCdfTables.DcSignQ0,
                    Av1DefaultCdfTables.EobPt16Q0, Av1DefaultCdfTables.EobPt32Q0, Av1DefaultCdfTables.EobPt64Q0,
                    Av1DefaultCdfTables.EobPt128Q0, Av1DefaultCdfTables.EobPt256Q0, Av1DefaultCdfTables.EobPt512Q0,
                    Av1DefaultCdfTables.EobPt1024Q0, Av1DefaultCdfTables.CoeffBaseEobQ0, Av1DefaultCdfTables.CoeffBaseQ0,
                    Av1DefaultCdfTables.CoeffBrQ0);
                break;
            case 1:
                Copy(c, Av1DefaultCdfTables.TxbSkipQ1, Av1DefaultCdfTables.EobExtraQ1, Av1DefaultCdfTables.DcSignQ1,
                    Av1DefaultCdfTables.EobPt16Q1, Av1DefaultCdfTables.EobPt32Q1, Av1DefaultCdfTables.EobPt64Q1,
                    Av1DefaultCdfTables.EobPt128Q1, Av1DefaultCdfTables.EobPt256Q1, Av1DefaultCdfTables.EobPt512Q1,
                    Av1DefaultCdfTables.EobPt1024Q1, Av1DefaultCdfTables.CoeffBaseEobQ1, Av1DefaultCdfTables.CoeffBaseQ1,
                    Av1DefaultCdfTables.CoeffBrQ1);
                break;
            case 2:
                Copy(c, Av1DefaultCdfTables.TxbSkipQ2, Av1DefaultCdfTables.EobExtraQ2, Av1DefaultCdfTables.DcSignQ2,
                    Av1DefaultCdfTables.EobPt16Q2, Av1DefaultCdfTables.EobPt32Q2, Av1DefaultCdfTables.EobPt64Q2,
                    Av1DefaultCdfTables.EobPt128Q2, Av1DefaultCdfTables.EobPt256Q2, Av1DefaultCdfTables.EobPt512Q2,
                    Av1DefaultCdfTables.EobPt1024Q2, Av1DefaultCdfTables.CoeffBaseEobQ2, Av1DefaultCdfTables.CoeffBaseQ2,
                    Av1DefaultCdfTables.CoeffBrQ2);
                break;
            default:
                Copy(c, Av1DefaultCdfTables.TxbSkipQ3, Av1DefaultCdfTables.EobExtraQ3, Av1DefaultCdfTables.DcSignQ3,
                    Av1DefaultCdfTables.EobPt16Q3, Av1DefaultCdfTables.EobPt32Q3, Av1DefaultCdfTables.EobPt64Q3,
                    Av1DefaultCdfTables.EobPt128Q3, Av1DefaultCdfTables.EobPt256Q3, Av1DefaultCdfTables.EobPt512Q3,
                    Av1DefaultCdfTables.EobPt1024Q3, Av1DefaultCdfTables.CoeffBaseEobQ3, Av1DefaultCdfTables.CoeffBaseQ3,
                    Av1DefaultCdfTables.CoeffBrQ3);
                break;
        }
    }

    private static void Copy(
        Span<ushort> c, ReadOnlySpan<ushort> txbSkip, ReadOnlySpan<ushort> eobExtra, ReadOnlySpan<ushort> dcSign,
        ReadOnlySpan<ushort> eob16, ReadOnlySpan<ushort> eob32, ReadOnlySpan<ushort> eob64, ReadOnlySpan<ushort> eob128,
        ReadOnlySpan<ushort> eob256, ReadOnlySpan<ushort> eob512, ReadOnlySpan<ushort> eob1024,
        ReadOnlySpan<ushort> baseEob, ReadOnlySpan<ushort> coeffBase, ReadOnlySpan<ushort> coeffBr)
    {
        txbSkip.CopyTo(c[TxbSkip0..]);
        eobExtra.CopyTo(c[EobExtra0..]);
        dcSign.CopyTo(c[DcSign0..]);
        eob16.CopyTo(c[EobPt160..]);
        eob32.CopyTo(c[EobPt320..]);
        eob64.CopyTo(c[EobPt640..]);
        eob128.CopyTo(c[EobPt1280..]);
        eob256.CopyTo(c[EobPt2560..]);
        eob512.CopyTo(c[EobPt5120..]);
        eob1024.CopyTo(c[EobPt10240..]);
        baseEob.CopyTo(c[CoeffBaseEob0..]);
        coeffBase.CopyTo(c[CoeffBase0..]);
        coeffBr.CopyTo(c[CoeffBr0..]);
    }
}
