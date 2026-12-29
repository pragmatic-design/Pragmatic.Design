namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     A codeword segment of a code-block (T.800 D.4.1): passes coded without a termination between them, by the
///     arithmetic coder or, in the bypass, raw. Its bytes arrive in pieces, one per packet that adds passes to it; each
///     piece is an offset and a length in the tile's packet data.
/// </summary>
internal sealed class Jpeg2000CodeBlockSegment(int firstPass, int maxPasses, bool isRaw)
{
    public int FirstPass => firstPass;

    /// <summary>How many passes the segment may hold before the next one starts.</summary>
    public int MaxPasses => maxPasses;

    public bool IsRaw => isRaw;

    public int Passes { get; set; }

    public List<(int Offset, int Length)> Pieces { get; } = [];

    public int Length => Pieces.Sum(p => p.Length);
}
