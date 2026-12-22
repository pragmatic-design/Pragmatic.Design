namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     An 8-bit frame being reconstructed, one array per plane. A plane is allocated to whole superblocks, because a
///     transform block at the frame's edge predicts and adds past the last 4x4 unit; nothing reads what lies there.
/// </summary>
internal sealed class Av1Frame
{
    public Av1Frame(int width, int height, int planes, int ssx, int ssy, int superblock)
    {
        Planes = planes;
        var alignedWidth = (width + superblock - 1) / superblock * superblock;
        var alignedHeight = (height + superblock - 1) / superblock * superblock;
        Samples = new byte[planes][];
        Stride = new int[planes];
        Width = new int[planes];
        Height = new int[planes];
        for (var plane = 0; plane < planes; plane++)
        {
            var sx = plane == 0 ? 0 : ssx;
            var sy = plane == 0 ? 0 : ssy;
            Stride[plane] = alignedWidth >> sx;
            Width[plane] = (width + sx) >> sx;
            Height[plane] = (height + sy) >> sy;
            Samples[plane] = new byte[Stride[plane] * (alignedHeight >> sy)];
        }
    }

    public int Planes { get; }

    public byte[][] Samples { get; }

    public int[] Stride { get; }

    /// <summary>The samples of each plane that belong to the picture, libaom's <c>(width + ss) >> ss</c>.</summary>
    public int[] Width { get; }

    public int[] Height { get; }
}
