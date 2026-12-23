namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>An observer that is told nothing it keeps: what decoding a picture for its pixels passes to the tile decoder.</summary>
internal sealed class Av1SilentObserver : IAv1SyntaxObserver
{
    private Av1SilentObserver()
    {
    }

    public static Av1SilentObserver Instance { get; } = new();

    public void Headers(Av1SequenceHeader sequence, Av1FrameHeader frame)
    {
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

    public void Block(int miRow, int miCol, Av1ModeInfo block, bool chromaReference, ReadOnlySpan<int> deltaLf)
    {
    }

    public void TransformBlock(
        int plane, int row, int col, int txSize, int txType, int eob, ReadOnlySpan<int> scanIndices,
        ReadOnlySpan<int> levels)
    {
    }
}
