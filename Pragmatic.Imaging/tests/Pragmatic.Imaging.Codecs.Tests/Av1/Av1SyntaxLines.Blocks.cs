using System.Globalization;
using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Tests.Av1;

/// <summary>The tile syntax lines of <c>syntax_dump.h</c>: R, C, M, B and T.</summary>
internal sealed partial class Av1SyntaxLines
{
    public void Restoration(int plane, int unit, int type, ReadOnlySpan<int> coefficients)
    {
        Append($"R {plane} {unit} {type}");
        if (type == 1)
            Append($" {coefficients[0]},{coefficients[1]},{coefficients[2]};{coefficients[3]},{coefficients[4]},{coefficients[5]}");
        else if (type == 2)
            Append($" {coefficients[0]}:{coefficients[1]},{coefficients[2]}");
        EndLine();
    }

    public void Cdef(int miRow, int miCol, int strength)
    {
        Append($"C {miRow} {miCol} {strength}");
        EndLine();
    }

    public void ColorMap(int plane, int rows, int cols, ReadOnlySpan<byte> map, int stride)
    {
        Append($"M {plane} {rows} {cols} ");
        for (var y = 0; y < rows; y++)
        {
            if (y > 0)
                Append("/");
            for (var x = 0; x < cols; x++)
                Append(map[y * stride + x].ToString(CultureInfo.InvariantCulture));
        }

        EndLine();
    }

    public void Block(int miRow, int miCol, Av1ModeInfo block, bool chromaReference, ReadOnlySpan<int> deltaLf)
    {
        var bsize = block.BlockSize;
        Append($"B {miRow} {miCol} bs={Av1Blocks.Wide(bsize)}x{Av1Blocks.High(bsize)} p={block.Partition}");
        Append($" skip={B(block.Skip)} seg={block.SegmentId} q={block.CurrentQIndex}");
        if (block.UseIntrabc)
        {
            Append($" ibc={block.MvRow},{block.MvCol}");
        }
        else
        {
            Append($" y={block.Mode},{block.AngleDeltaY}");
            if (chromaReference)
            {
                Append($" uv={block.UvMode},{block.AngleDeltaUv}");
                if (block.UvMode == Av1ModeInfo.UvCfl)
                    Append($" cfl={block.CflAlphaIndex},{block.CflAlphaSigns}");
            }

            if (block.PaletteSizeY != 0)
                Append($" py={Colors(block.PaletteColors.AsSpan(0, block.PaletteSizeY))}");
            if (block.PaletteSizeUv != 0)
                Append($" puv={Colors(block.PaletteColors.AsSpan(8, block.PaletteSizeUv))};{Colors(block.PaletteColors.AsSpan(16, block.PaletteSizeUv))}");
            if (block.UseFilterIntra)
                Append($" fi={block.FilterIntraMode}");
        }

        Append($" tx={Av1TxSizes.Wide[block.TxSize]}x{Av1TxSizes.High[block.TxSize]}");
        if (deltaLf.Length > 0)
            Append($" dlf={List(deltaLf)}");
        EndLine();
    }

    public void TransformBlock(
        int plane, int row, int col, int txSize, int txType, int eob, ReadOnlySpan<int> scanIndices,
        ReadOnlySpan<int> levels)
    {
        Append($"T {plane} {row} {col} {Av1TxSizes.Wide[txSize]}x{Av1TxSizes.High[txSize]}");
        if (eob == 0)
        {
            Append(" eob=0");
            EndLine();
            return;
        }

        Append($" type={txType} eob={eob}");
        for (var i = 0; i < levels.Length; i++)
            Append($" {scanIndices[i]}:{levels[i]}");
        EndLine();
    }

    private static string Colors(ReadOnlySpan<ushort> colors)
    {
        var values = new int[colors.Length];
        for (var i = 0; i < colors.Length; i++)
            values[i] = colors[i];
        return List(values);
    }
}
