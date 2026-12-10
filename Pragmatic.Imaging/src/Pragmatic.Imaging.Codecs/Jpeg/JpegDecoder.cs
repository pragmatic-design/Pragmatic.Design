using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using Pragmatic.Imaging.Codecs.Color;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>
///     JPEG to 8-bit RGBA: baseline and extended sequential, and progressive, Huffman- or arithmetic-coded,
///     8-bit or 12-bit (rounded to 8), greyscale, YCbCr, CMYK or YCCK, with restart intervals. Not: lossless
///     and hierarchical frames, which are rare enough in the wild that they stay a typed refusal.
/// </summary>
public static partial class JpegDecoder
{
    /// <summary>The image's size from its frame header, without decoding anything else.</summary>
    public static (int Width, int Height) Identify(ReadOnlySpan<byte> encoded)
    {
        var segment = FindFrameHeader(encoded, out _);
        if (segment.Length < 5)
            throw new ImageDecodeException("JPEG frame header is too short.");
        return (BinaryPrimitives.ReadUInt16BigEndian(segment[3..]), BinaryPrimitives.ReadUInt16BigEndian(segment[1..]));
    }

    /// <summary>
    ///     Whether <see cref="Decode" /> handles this file's kind of frame: baseline, extended sequential or
    ///     progressive, Huffman or arithmetic coding, 8-bit samples or 12 outside baseline, one, three or four
    ///     components. Read from the frame header alone, so a caller can route the file elsewhere before decoding
    ///     anything. A file that passes can still fail to decode when its data is corrupt.
    /// </summary>
    public static bool CanDecode(ReadOnlySpan<byte> encoded)
    {
        var segment = FindFrameHeader(encoded, out var marker);
        return marker is JpegMarker.Sof0 or JpegMarker.Sof1 or JpegMarker.Sof2 or JpegMarker.Sof9 or JpegMarker.Sof10
            && segment.Length >= 6
            && (segment[0] == 8 || (segment[0] == 12 && marker != JpegMarker.Sof0))
            && segment[5] is 1 or 3 or 4;
    }

    private static ReadOnlySpan<byte> FindFrameHeader(ReadOnlySpan<byte> encoded, out byte frameMarker)
    {
        if (encoded.Length < 4 || encoded[0] != 0xFF || encoded[1] != JpegMarker.Soi)
            throw new ImageDecodeException("The bytes do not start with a JPEG SOI marker.");

        var position = 2;
        while (true)
        {
            position = NextMarker(encoded, position, out var marker);
            if (marker == JpegMarker.Eoi || marker == JpegMarker.Sos)
                throw new ImageDecodeException("JPEG has no frame header before its scan data.");
            if (marker >= JpegMarker.Rst0 && marker <= JpegMarker.Rst7)
                continue;

            var length = ReadSegmentLength(encoded, position);
            if (marker is >= 0xC0 and <= 0xCF and not JpegMarker.Dht and not 0xC8 and not 0xCC)
            {
                frameMarker = marker;
                return encoded.Slice(position + 2, length - 2);
            }

            position += length;
        }
    }

    /// <summary>
    ///     The largest reduction that still leaves the image at least <paramref name="minWidth" /> ×
    ///     <paramref name="minHeight" />: the decode scale for a thumbnail that will be resized down from there.
    /// </summary>
    public static JpegScale ScaleToCover(int width, int height, int minWidth, int minHeight)
    {
        foreach (var scale in (ReadOnlySpan<JpegScale>)[JpegScale.Eighth, JpegScale.Quarter, JpegScale.Half])
        {
            var d = (int)scale;
            if ((width + d - 1) / d >= minWidth && (height + d - 1) / d >= minHeight)
                return scale;
        }

        return JpegScale.Full;
    }

    /// <summary>Decodes the whole image, at its own size or at a fraction of it (see <see cref="JpegScale" />).</summary>
    public static PixelBuffer Decode(ReadOnlyMemory<byte> encoded, JpegScale scale = JpegScale.Full) => DecodeToSrgb(encoded, scale, null);

    /// <summary>
    ///     <see cref="Decode" />, each row converted by <paramref name="toSrgb" />, when there is one, as soon as it is written and while it
    ///     is still in cache: the bytes of decoding the whole image and then converting it, without reading the image a second time (#1053).
    /// </summary>
    internal static PixelBuffer DecodeToSrgb(ReadOnlyMemory<byte> encoded, JpegScale scale, SrgbMatrixTransform8? toSrgb)
    {
        if (scale is not (JpegScale.Full or JpegScale.Half or JpegScale.Quarter or JpegScale.Eighth))
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale is 1, 1/2, 1/4 or 1/8.");

        var rented = new List<byte[]>();
        var rentedCoefficients = new List<short[]>();
        PixelBuffer? output = null;
        try
        {
            var whole = new WholePlanes();
            var frame = DecodeFrame(encoded.Span, scale, ArrayPool<byte>.Shared, rented, rentedCoefficients, ref whole);
            output = new PixelBuffer(frame.OutputWidth, frame.OutputHeight);
            JpegColorConverter.ToRgba(frame, output, toSrgb);
            return output;
        }
        catch
        {
            output?.Dispose();
            throw;
        }
        finally
        {
            Return(ArrayPool<byte>.Shared, rented, rentedCoefficients);
        }
    }

    /// <summary>
    ///     Decodes the image, at its own size or at a fraction of it, and hands its RGBA rows to <paramref name="sink" /> top to bottom
    ///     instead of keeping them: the bytes <see cref="Decode" /> would put in its buffer, without the buffer. A sequential file whose
    ///     scan carries every component is decoded a band at a time into rings of three bands (<see cref="JpegFrame.Banded" />), so
    ///     its planes are as tall as three rows of MCUs, not as the image; a progressive file, or one whose components come in
    ///     separate scans, keeps whole planes.
    /// </summary>
    internal static void DecodeRows(ReadOnlyMemory<byte> encoded, JpegScale scale, IRowSink sink) =>
        DecodeRows(encoded, scale, sink, ArrayPool<byte>.Shared);

    /// <summary><see cref="DecodeRows(ReadOnlyMemory{byte}, JpegScale, IRowSink)" />, its planes rented from <paramref name="planes" />.</summary>
    internal static void DecodeRows(ReadOnlyMemory<byte> encoded, JpegScale scale, IRowSink sink, ArrayPool<byte> planes)
    {
        if (scale is not (JpegScale.Full or JpegScale.Half or JpegScale.Quarter or JpegScale.Eighth))
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale is 1, 1/2, 1/4 or 1/8.");

        var rented = new List<byte[]>();
        var rentedCoefficients = new List<short[]>();
        // A plain local, not a using: the struct's state changes as the scan goes, and a using variable is read-only.
        var rows = new JpegBandedRows(sink);
        try
        {
            var frame = DecodeFrame(encoded.Span, scale, planes, rented, rentedCoefficients, ref rows);
            if (rows.Began)
                rows.Finish();
            else
                JpegColorConverter.ToRows(frame, sink);
        }
        finally
        {
            rows.Dispose();
            Return(planes, rented, rentedCoefficients);
        }
    }

    /// <summary>The size <see cref="Decode" /> gives at <paramref name="scale" />, from the frame header.</summary>
    internal static (int Width, int Height) DecodedSize(ReadOnlySpan<byte> encoded, JpegScale scale)
    {
        var (width, height) = Identify(encoded);
        return (JpegFrame.Scaled(width, scale), JpegFrame.Scaled(height, scale));
    }

    /// <summary>
    ///     Decodes the image to its components without converting their colour, as zune-jpeg does when its output
    ///     colour space is the input's: the luma of a greyscale image, or Y, Cb and Cr of each pixel, the chroma brought
    ///     up to full size. This is what a JPEG-compressed TIFF strip holds for the TIFF crate.
    /// </summary>
    /// <returns>A pooled array holding width × height × components bytes; the caller returns it to the shared pool.</returns>
    internal static byte[] DecodeComponents(ReadOnlySpan<byte> encoded, out int width, out int height, out int components)
    {
        var rented = new List<byte[]>();
        var rentedCoefficients = new List<short[]>();
        try
        {
            var whole = new WholePlanes();
            var frame = DecodeFrame(encoded, JpegScale.Full, ArrayPool<byte>.Shared, rented, rentedCoefficients, ref whole);
            width = frame.OutputWidth;
            height = frame.OutputHeight;
            components = frame.Components.Length;
            var output = ArrayPool<byte>.Shared.Rent(width * height * components);
            JpegColorConverter.ToComponents(frame, output);
            return output;
        }
        finally
        {
            Return(ArrayPool<byte>.Shared, rented, rentedCoefficients);
        }
    }

    private static void Return(ArrayPool<byte> planes, List<byte[]> rented, List<short[]> rentedCoefficients)
    {
        foreach (var plane in rented)
            planes.Return(plane);
        foreach (var coefficients in rentedCoefficients)
            ArrayPool<short>.Shared.Return(coefficients);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static JpegFrame DecodeFrame<TListener>(ReadOnlySpan<byte> data, JpegScale scale, ArrayPool<byte> planes, List<byte[]> rented,
        List<short[]> rentedCoefficients, ref TListener listener)
        where TListener : struct, IJpegBandListener
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != JpegMarker.Soi)
            throw new ImageDecodeException("The bytes do not start with a JPEG SOI marker.");

        var quantization = new ushort[4][];
        var dcTables = new JpegHuffmanTable?[4];
        var acTables = new JpegHuffmanTable?[4];
        JpegFrame? frame = null;
        var restartInterval = 0;
        var adobeTransform = -1;
        var jfif = false;
        // Only an arithmetic-coded file has any: a Huffman decode allocates nothing for it.
        JpegArithmeticConditioning? conditioning = null;
        {
            var position = 2;
            while (true)
            {
                position = NextMarker(data, position, out var marker);
                if (marker == JpegMarker.Eoi)
                    break;
                if (marker >= JpegMarker.Rst0 && marker <= JpegMarker.Rst7)
                    continue; // A stray restart marker between segments: nothing to read.

                var length = ReadSegmentLength(data, position);
                var segment = data.Slice(position + 2, length - 2);
                position += length;

                switch (marker)
                {
                    case JpegMarker.Sof0 or JpegMarker.Sof1 or JpegMarker.Sof2 or JpegMarker.Sof9 or JpegMarker.Sof10:
                        if (frame is not null)
                            throw new ImageDecodeException("JPEG has more than one frame header.");
                        frame = JpegFrame.Parse(marker, segment, scale);
                        frame.SettleColourSpace(jfif, adobeTransform);
                        break;
                    case JpegMarker.App0:
                        // "JFIF" and a zero, then the version, units, densities and thumbnail size: 14 bytes, as libjpeg checks.
                        jfif |= segment.Length >= 14 && segment[..5].SequenceEqual("JFIF\0"u8);
                        frame?.SettleColourSpace(jfif, adobeTransform);
                        break;
                    case JpegMarker.Dac:
                        (conditioning ??= new JpegArithmeticConditioning()).Read(segment);
                        break;
                    case JpegMarker.App14:
                        // "Adobe", version, two flag words, then the transform: 0 none (RGB or CMYK), 1 YCbCr, 2 YCCK.
                        if (segment.Length >= 12 && segment[..5].SequenceEqual("Adobe"u8))
                            adobeTransform = segment[11];
                        frame?.SettleColourSpace(jfif, adobeTransform);
                        break;
                    case >= 0xC3 and <= 0xCF and not JpegMarker.Dht:
                        throw new ImageDecodeException($"JPEG frame type 0x{marker:X2} (lossless or hierarchical) is not supported.");
                    case JpegMarker.Dqt:
                        ReadQuantizationTables(segment, quantization);
                        break;
                    case JpegMarker.Dht:
                        ReadHuffmanTables(segment, dcTables, acTables);
                        break;
                    case JpegMarker.Dri:
                        if (segment.Length < 2)
                            throw new ImageDecodeException("JPEG DRI segment is too short.");
                        restartInterval = BinaryPrimitives.ReadUInt16BigEndian(segment);
                        break;
                    case JpegMarker.Sos:
                        if (frame is null)
                            throw new ImageDecodeException("JPEG scan appears before the frame header.");
                        var scan = JpegScan.Parse(segment, frame);
                        if (rented.Count == 0)
                        {
                            // The first scan says whether the planes can be bands: its components are the whole frame's.
                            frame.Banded = listener.Bands && !frame.KeepsCoefficients && scan.Components.Length == frame.Components.Length;
                            AllocatePlanes(frame, planes, rented, rentedCoefficients);
                            if (frame.Banded)
                                listener.Begin(frame);
                        }
                        else if (frame.Banded)
                        {
                            throw new ImageDecodeException("JPEG sequential frame has another scan after one that carried every component.");
                        }

                        if (frame.Arithmetic)
                        {
                            conditioning ??= new JpegArithmeticConditioning();
                            position = new JpegArithmeticScanDecoder(data, position, frame, scan, conditioning, restartInterval).Decode();
                        }
                        else
                        {
                            var decoder = new JpegScanDecoder(data, position, frame, scan, dcTables, acTables, quantization, restartInterval);
                            position = decoder.Decode(ref listener);
                        }

                        break;
                    // APPn, COM, DNL and the rest: skipped. EXIF orientation is a later concern.
                }
            }

            if (frame is null)
                throw new ImageDecodeException("JPEG has no frame header.");
            // Its planes would be pooled memory no scan wrote: another image's bytes, handed on as this one's. libjpeg refuses it too.
            if (rented.Count == 0)
                throw new ImageDecodeException("JPEG has a frame header and no scan: it contains no image.");
            if (frame.KeepsCoefficients)
                TransformCoefficients(frame, quantization);
            return frame;
        }
    }

    private static void AllocatePlanes(JpegFrame frame, ArrayPool<byte> planes, List<byte[]> rented, List<short[]> rentedCoefficients)
    {
        foreach (var c in frame.Components)
        {
            if (frame.Banded)
                c.RingRows = JpegFrame.BandRing * (frame.Components.Length == 1 ? 1 : c.VerticalFactor) * c.BlockSize;
            var plane = planes.Rent(c.PlaneStride * (frame.Banded ? c.RingRows : c.PlaneHeight));
            rented.Add(plane);
            c.Plane = plane;
            if (frame.KeepsCoefficients)
            {
                var count = c.PaddedBlocksPerLine * c.PaddedBlocksPerColumn * 64;
                var coefficients = ArrayPool<short>.Shared.Rent(count);
                Array.Clear(coefficients, 0, count);
                rentedCoefficients.Add(coefficients);
                c.Coefficients = coefficients;
            }
        }
    }

    /// <summary>
    ///     After the last scan of a frame that keeps its coefficients: dequantise every block and transform it into its plane. A
    ///     12-bit block is dequantised into 32 bits, where its products fit, and brought to 8 bits by its own transform.
    /// </summary>
    private static void TransformCoefficients(JpegFrame frame, ushort[][] quantization)
    {
        Span<short> block = stackalloc short[64];
        Span<int> wide = stackalloc int[64];
        Span<int> natural = stackalloc int[64];
        var zigzag = JpegMarker.Zigzag;
        foreach (var c in frame.Components)
        {
            var q = quantization[c.QuantizationTableId]
                ?? throw new ImageDecodeException($"JPEG component uses quantisation table {c.QuantizationTableId}, which was not defined.");
            // The table is in zigzag order; the coefficients are in natural order.
            for (var k = 0; k < 64; k++)
                natural[zigzag[k]] = q[k];

            for (var row = 0; row < c.PaddedBlocksPerColumn; row++)
            {
                for (var col = 0; col < c.PaddedBlocksPerLine; col++)
                {
                    var source = c.Coefficients.AsSpan((row * c.PaddedBlocksPerLine + col) * 64, 64);
                    var n = c.BlockSize;
                    var plane = c.Plane.AsSpan(row * n * c.PlaneStride + col * n);
                    if (frame.Precision != 8)
                    {
                        for (var i = 0; i < 64; i++)
                            wide[i] = source[i] * natural[i];
                        JpegIdct12.Transform(wide, n, plane, c.PlaneStride);
                        continue;
                    }

                    for (var i = 0; i < 64; i++)
                        block[i] = (short)(source[i] * natural[i]);
                    if (n == 8)
                        JpegIdct.Transform(block, plane, c.PlaneStride);
                    else
                        JpegIdctScaled.Transform(block, n, plane, c.PlaneStride);
                }
            }
        }
    }
}
