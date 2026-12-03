using System.Buffers;
using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Qoi;

/// <summary>
///     Writes RGBA as QOI, choosing each chunk as the reference encoder does, so the file is the one it writes: three
///     channels when every pixel is opaque, four otherwise; the colour space byte 0, sRGB with linear alpha.
/// </summary>
public static class QoiEncoder
{
    /// <exception cref="ArgumentException">The image has more pixels than the format allows.</exception>
    public static byte[] Encode(PixelBuffer image)
    {
        using var output = new MemoryStream();
        Write(image, output);
        return output.ToArray();
    }

    /// <exception cref="ArgumentException">The image has more pixels than the format allows.</exception>
    public static void Write(PixelBuffer image, Stream output)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);
        if ((long)image.Width * image.Height > 400_000_000)
            throw new ArgumentException($"A {image.Width} x {image.Height} image has more pixels than a QOI file allows.", nameof(image));
        using var lease = new Rgba8Lease(image);
        var rgba = lease.Image.Pixels;

        Span<byte> header = stackalloc byte[QoiFormat.HeaderSize];
        "qoif"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32BigEndian(header[4..], (uint)image.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header[8..], (uint)image.Height);
        header[12] = (byte)(Opaque(rgba) ? 3 : 4);
        header[13] = 0;
        output.Write(header);

        // At most five bytes a pixel: a whole row's worst case fits, and is written a row at a time.
        var buffer = ArrayPool<byte>.Shared.Rent(image.Width * 5 + 1);
        try
        {
            Chunks(rgba, image.Width, buffer, output);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        output.Write(QoiFormat.EndMarker);
    }

    private static bool Opaque(ReadOnlySpan<byte> rgba)
    {
        for (var i = 3; i < rgba.Length; i += 4)
        {
            if (rgba[i] != 255)
                return false;
        }

        return true;
    }

    private static void Chunks(ReadOnlySpan<byte> rgba, int width, byte[] buffer, Stream output)
    {
        Span<byte> index = stackalloc byte[64 * 4];
        index.Clear();
        byte pr = 0, pg = 0, pb = 0, pa = 255;
        var run = 0;
        var n = 0;
        var last = rgba.Length - 4;
        for (var p = 0; p <= last; p += 4)
        {
            byte r = rgba[p], g = rgba[p + 1], b = rgba[p + 2], a = rgba[p + 3];
            if (r == pr && g == pg && b == pb && a == pa)
            {
                run++;
                if (run == 62 || p == last)
                {
                    buffer[n++] = (byte)(QoiFormat.OpRun | (run - 1));
                    run = 0;
                }
            }
            else
            {
                if (run > 0)
                {
                    buffer[n++] = (byte)(QoiFormat.OpRun | (run - 1));
                    run = 0;
                }

                var slot = QoiFormat.Hash(r, g, b, a) * 4;
                if (index[slot] == r && index[slot + 1] == g && index[slot + 2] == b && index[slot + 3] == a)
                {
                    buffer[n++] = (byte)(QoiFormat.OpIndex | (slot / 4));
                }
                else
                {
                    index[slot] = r;
                    index[slot + 1] = g;
                    index[slot + 2] = b;
                    index[slot + 3] = a;
                    if (a == pa)
                    {
                        var vr = (sbyte)(r - pr);
                        var vg = (sbyte)(g - pg);
                        var vb = (sbyte)(b - pb);
                        var vgr = vr - vg;
                        var vgb = vb - vg;
                        if (vr is > -3 and < 2 && vg is > -3 and < 2 && vb is > -3 and < 2)
                        {
                            buffer[n++] = (byte)(QoiFormat.OpDiff | ((vr + 2) << 4) | ((vg + 2) << 2) | (vb + 2));
                        }
                        else if (vgr is > -9 and < 8 && vg is > -33 and < 32 && vgb is > -9 and < 8)
                        {
                            buffer[n++] = (byte)(QoiFormat.OpLuma | (vg + 32));
                            buffer[n++] = (byte)(((vgr + 8) << 4) | (vgb + 8));
                        }
                        else
                        {
                            buffer[n++] = QoiFormat.OpRgb;
                            buffer[n++] = r;
                            buffer[n++] = g;
                            buffer[n++] = b;
                        }
                    }
                    else
                    {
                        buffer[n++] = QoiFormat.OpRgba;
                        buffer[n++] = r;
                        buffer[n++] = g;
                        buffer[n++] = b;
                        buffer[n++] = a;
                    }
                }
            }

            pr = r;
            pg = g;
            pb = b;
            pa = a;
            if ((p / 4 + 1) % width == 0)
            {
                output.Write(buffer, 0, n);
                n = 0;
            }
        }

        output.Write(buffer, 0, n);
    }
}
