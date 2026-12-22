using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Tests.Av1;

/// <summary>
///     The ways a stream predicts its blocks, named as libaom names them: each luma and chroma mode, filter intra by
///     mode, palette, intra block copy, angle deltas and lossless blocks.
/// </summary>
internal sealed class Av1PredictionModes : IAv1SyntaxObserver
{
    private static readonly string[] Names =
        ["DC", "V", "H", "D45", "D135", "D113", "D157", "D203", "D67", "SMOOTH", "SMOOTH_V", "SMOOTH_H", "PAETH", "CFL"];

    private bool _lossless;
    private int _ssx;
    private int _ssy;

    public HashSet<string> Seen { get; } = [];

    public void Headers(Av1SequenceHeader sequence, Av1FrameHeader frame)
    {
        _lossless = frame.CodedLossless;
        _ssx = sequence.SubsamplingX;
        _ssy = sequence.SubsamplingY;
    }

    public void Block(int miRow, int miCol, Av1ModeInfo block, bool chromaReference, ReadOnlySpan<int> deltaLf)
    {
        if (block.UseIntrabc)
        {
            Seen.Add("intrabc");
            // The vector is in eighths of a luma pixel: an odd pixel count lands between two subsampled chroma samples.
            var oddAcross = _ssx != 0 && ((block.MvCol >> 3) & 1) != 0;
            var oddDown = _ssy != 0 && ((block.MvRow >> 3) & 1) != 0;
            if (chromaReference && oddAcross && oddDown)
                Seen.Add("intrabc chroma between four samples");
            else if (chromaReference && (oddAcross || oddDown))
                Seen.Add("intrabc chroma between two samples");
            return;
        }

        if (_lossless)
            Seen.Add("lossless");
        if (block.PaletteSizeY > 0)
            Seen.Add("palette Y");
        else if (block.UseFilterIntra)
            Seen.Add($"filter intra {block.FilterIntraMode}");
        else
            Seen.Add($"Y {Names[block.Mode]}");
        if (block.AngleDeltaY != 0)
            Seen.Add("angle delta Y");
        if (!chromaReference)
            return;
        Seen.Add(block.PaletteSizeUv > 0 ? "palette UV" : $"UV {Names[block.UvMode]}");
        if (block.AngleDeltaUv != 0)
            Seen.Add("angle delta UV");
    }

    public void Restoration(int plane, int unit, int type, ReadOnlySpan<int> coefficients)
    {
    }

    public void Cdef(int miRow, int miCol, int strength)
    {
    }

    public void ColorMap(int plane, int rows, int cols, ReadOnlySpan<byte> map, int stride)
    {
    }

    public void TransformBlock(
        int plane, int row, int col, int txSize, int txType, int eob, ReadOnlySpan<int> scanIndices, ReadOnlySpan<int> levels)
    {
    }
}
