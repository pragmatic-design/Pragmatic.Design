using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     An 8-bit frame being reconstructed, one array per plane. A plane is allocated to whole superblocks, because a
///     transform block at the frame's edge predicts and adds past the last 4x4 unit; nothing reads what lies there.
/// </summary>
/// <remarks>
///     The planes come from the shared array pool, so a pooled array can be longer than its plane, and go back with
///     <see cref="Release" />; a frame never released is left to the collector, as any array would be.
/// </remarks>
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
        Length = new int[planes];
        for (var plane = 0; plane < planes; plane++)
        {
            var sx = plane == 0 ? 0 : ssx;
            var sy = plane == 0 ? 0 : ssy;
            Stride[plane] = alignedWidth >> sx;
            Width[plane] = (width + sx) >> sx;
            Height[plane] = (height + sy) >> sy;
            Length[plane] = Stride[plane] * (alignedHeight >> sy);
            Samples[plane] = ArrayPool<byte>.Shared.Rent(Length[plane]);
            // A pooled array holds what its last user left; a fresh plane starts from zeros, as a new array would.
            Samples[plane].AsSpan(0, Length[plane]).Clear();
        }
    }

    private Av1Frame(Av1Frame other)
    {
        Planes = other.Planes;
        Samples = new byte[Planes][];
        Stride = (int[])other.Stride.Clone();
        Width = (int[])other.Width.Clone();
        Height = (int[])other.Height.Clone();
        Length = (int[])other.Length.Clone();
        for (var plane = 0; plane < Planes; plane++)
        {
            Samples[plane] = ArrayPool<byte>.Shared.Rent(Length[plane]);
            other.Samples[plane].AsSpan(0, Length[plane]).CopyTo(Samples[plane]);
        }
    }

    public int Planes { get; }

    public byte[][] Samples { get; }

    public int[] Stride { get; }

    /// <summary>The samples of each plane that belong to the picture, libaom's <c>(width + ss) >> ss</c>.</summary>
    public int[] Width { get; }

    public int[] Height { get; }

    /// <summary>The samples each plane holds, its stride times its rows to whole superblocks.</summary>
    private int[] Length { get; }

    /// <summary>A copy with its own samples.</summary>
    public Av1Frame Clone() => new(this);

    /// <summary>Gives the planes back to the pool; the frame is not read again.</summary>
    public void Release()
    {
        for (var plane = 0; plane < Planes; plane++)
        {
            if (Samples[plane].Length > 0)
                ArrayPool<byte>.Shared.Return(Samples[plane]);
            Samples[plane] = [];
        }
    }
}
