namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     A code-block (T.800 B.7): a rectangle of its subband, from the subband's origin, and what the packet headers
///     have said of it so far: whether it is included yet, its zero bit-planes, its <c>Lblock</c>, and its segments.
/// </summary>
internal sealed class Jpeg2000CodeBlock(int x0, int y0, int x1, int y1)
{
    public int X0 => x0;
    public int Y0 => y0;
    public int X1 => x1;
    public int Y1 => y1;
    public int Width => x1 - x0;
    public int Height => y1 - y0;

    public bool IsIncluded { get; set; }

    public int ZeroBitPlanes { get; set; }

    /// <summary>The bits a length starts from (B.10.7.1), 3 until a packet raises it.</summary>
    public int LBlock { get; set; } = 3;

    /// <summary>The passes the packets have added, in all segments.</summary>
    public int Passes { get; set; }

    public List<Jpeg2000CodeBlockSegment> Segments { get; } = [];

    /// <summary>What the packet being read adds: to which segment, how many passes, and how many bytes.</summary>
    public List<(Jpeg2000CodeBlockSegment Segment, int Passes, int Length)> Pending { get; } = [];
}
