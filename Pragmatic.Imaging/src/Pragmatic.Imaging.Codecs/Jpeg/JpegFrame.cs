using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>What SOF says: the image size, the components and their geometry in MCUs.</summary>
internal sealed class JpegFrame
{
    private JpegFrame(int width, int height, bool progressive, bool arithmetic, byte precision, JpegComponent[] components, JpegScale scale)
    {
        Width = width;
        Height = height;
        Progressive = progressive;
        _coding = (byte)((arithmetic ? ArithmeticBit : 0) | precision);
        Components = components;
        Scale = scale;
        var denominator = (int)scale;
        OutputWidth = Scaled(width, scale);
        OutputHeight = Scaled(height, scale);
        MaxHorizontalFactor = components.Max(c => c.HorizontalFactor);
        MaxVerticalFactor = components.Max(c => c.VerticalFactor);
        McuWidth = 8 * MaxHorizontalFactor;
        McuHeight = 8 * MaxVerticalFactor;
        McusPerLine = (width + McuWidth - 1) / McuWidth;
        McusPerColumn = (height + McuHeight - 1) / McuHeight;

        foreach (var c in components)
        {
            c.Width = (int)Math.Ceiling((double)width * c.HorizontalFactor / MaxHorizontalFactor);
            c.Height = (int)Math.Ceiling((double)height * c.VerticalFactor / MaxVerticalFactor);
            c.ScaledWidth = (c.Width + denominator - 1) / denominator;
            c.ScaledHeight = (c.Height + denominator - 1) / denominator;
            c.BlocksPerLine = (c.Width + 7) / 8;
            c.BlocksPerColumn = (c.Height + 7) / 8;
            c.PaddedBlocksPerLine = McusPerLine * c.HorizontalFactor;
            c.PaddedBlocksPerColumn = McusPerColumn * c.VerticalFactor;
            c.BlockSize = 8 / denominator;
        }
    }

    /// <summary>The image's own size, as the file states it.</summary>
    public int Width { get; }

    public int Height { get; }

    public JpegScale Scale { get; }

    /// <summary>The size decoded: the image's own at <see cref="JpegScale.Full" />, a fraction of it otherwise.</summary>
    public int OutputWidth { get; }

    public int OutputHeight { get; }

    public bool Progressive { get; }

    private const int ArithmeticBit = 0x80;

    // The coding and the precision in one byte: the frame's fields fill 56 bytes to the last, and two more fields made every
    // decode's frame, Huffman and 8-bit included, eight bytes larger.
    private readonly byte _coding;

    /// <summary>Whether the scans are arithmetic-coded (SOF9, SOF10) rather than Huffman-coded.</summary>
    public bool Arithmetic => (_coding & ArithmeticBit) != 0;

    /// <summary>Bits per sample, 8 or 12. A 12-bit frame is decoded to 8 bits, each sample rounded.</summary>
    public int Precision => _coding & ~ArithmeticBit;

    /// <summary>
    ///     Whether the scans gather each component's coefficients, not dequantised, for one transform after the last scan, instead
    ///     of transforming each block into the plane as it is decoded: a progressive frame, whose blocks are final only after every
    ///     scan; an arithmetic-coded one, whose decoder writes coefficients alone; and a 12-bit one, whose dequantised coefficients
    ///     do not fit the 16 bits the sequential Huffman path dequantises into.
    /// </summary>
    public bool KeepsCoefficients => Progressive || Arithmetic || Precision != 8;

    public JpegComponent[] Components { get; }

    /// <summary>
    ///     Whether a four-component frame holds YCCK, as its Adobe marker (APP14) says with transform 2, and libjpeg assumes for any
    ///     transform but 0: Y, Cb and Cr of C, M and Y, taken as the inverse of what a CMYK frame stores, and K as a CMYK frame
    ///     stores it. Otherwise the four are CMYK, inverted as Adobe writes them: 255 is no ink.
    /// </summary>
    public bool Ycck => _colourSpace == YcckSpace;

    /// <summary>
    ///     Whether a three-component frame holds R, G and B as they are, not YCbCr: what its markers say by libjpeg's rule
    ///     (<see cref="SettleColourSpace" />).
    /// </summary>
    public bool Rgb => _colourSpace == RgbSpace;

    private const byte YcckSpace = 1;
    private const byte RgbSpace = 2;

    // One byte for both, not two bools: a fifth byte after the frame's ints and flags grows every frame by 8 bytes, which the
    // allocation ratchet counts on each decode.
    private byte _colourSpace;

    /// <summary>
    ///     The colour space of three or four components, as libjpeg's <c>default_decompress_parms</c> settles it, since T.81 leaves
    ///     it to the markers. Three: a JFIF marker means YCbCr; else an Adobe marker means RGB for transform 0 and YCbCr for any
    ///     other; else components named R, G and B are RGB, and any others YCbCr. Four: an Adobe marker means CMYK for transform 0
    ///     and YCCK for any other; without one, CMYK.
    /// </summary>
    /// <param name="jfif">Whether the file has a JFIF APP0 marker.</param>
    /// <param name="adobeTransform">The Adobe APP14 marker's transform, or -1 when there is none.</param>
    public void SettleColourSpace(bool jfif, int adobeTransform)
    {
        var ycck = Components.Length == 4 && adobeTransform > 0;
        var rgb = Components.Length == 3 && !jfif && (adobeTransform == 0
                                                      || adobeTransform < 0 && Components[0].Id == 'R' && Components[1].Id == 'G' && Components[2].Id == 'B');
        _colourSpace = ycck ? YcckSpace : rgb ? RgbSpace : (byte)0;
    }

    public int MaxHorizontalFactor { get; }

    public int MaxVerticalFactor { get; }

    public int McuWidth { get; }

    public int McuHeight { get; }

    public int McusPerLine { get; }

    public int McusPerColumn { get; }

    /// <summary>
    ///     Bands a banded frame's planes hold: the band being decoded, the one whose rows are being converted, and the one before
    ///     it, whose last chroma row the triangle filter of the first converted row still reads.
    /// </summary>
    public const int BandRing = 3;

    /// <summary>
    ///     Whether the planes are rings of <see cref="BandRing" /> bands, each band converted to rows as soon as the next one is
    ///     decoded, instead of whole components. A band is a row of MCUs, or a row of blocks when the frame has one component,
    ///     whose single scan is never interleaved. Only a sequential frame whose first scan carries every component bands: a
    ///     progressive one needs every scan before any block is final, and components in separate scans arrive one after another.
    /// </summary>
    public bool Banded { get; set; }

    /// <summary>Output rows a band becomes at the decode scale.</summary>
    public int BandHeight => (Components.Length == 1 ? 1 : MaxVerticalFactor) * Components[0].BlockSize;

    /// <summary>A side of the image at the decode scale: rounded up, so a partial block still makes a sample.</summary>
    public static int Scaled(int length, JpegScale scale) => (length + (int)scale - 1) / (int)scale;

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static JpegFrame Parse(byte marker, ReadOnlySpan<byte> segment, JpegScale scale = JpegScale.Full)
    {
        if (segment.Length < 6)
            throw new ImageDecodeException("JPEG frame header is too short.");
        if (marker is not (JpegMarker.Sof0 or JpegMarker.Sof1 or JpegMarker.Sof2 or JpegMarker.Sof9 or JpegMarker.Sof10))
            throw new ImageDecodeException($"JPEG frame type 0x{marker:X2} (lossless or hierarchical) is not supported.");
        // Baseline is 8-bit by definition (T.81, B.2.2); the extended and progressive processes allow 12.
        if (segment[0] != 8 && (segment[0] != 12 || marker == JpegMarker.Sof0))
            throw new ImageDecodeException($"JPEG frame type 0x{marker:X2} with {segment[0]}-bit samples is not supported; 8 and 12 bits are.");

        var height = BinaryPrimitives.ReadUInt16BigEndian(segment[1..]);
        var width = BinaryPrimitives.ReadUInt16BigEndian(segment[3..]);
        var count = segment[5];
        if (width == 0 || height == 0)
            throw new ImageDecodeException("JPEG frame has a zero dimension (a DNL-defined height is not supported).");
        if (count is not (1 or 3 or 4))
            throw new ImageDecodeException($"JPEG with {count} components is not supported; greyscale, YCbCr, CMYK and YCCK are.");
        if (segment.Length < 6 + count * 3)
            throw new ImageDecodeException("JPEG frame header is shorter than its component count says.");

        var components = new JpegComponent[count];
        for (var i = 0; i < count; i++)
        {
            var at = 6 + i * 3;
            var h = segment[at + 1] >> 4;
            var v = segment[at + 1] & 15;
            if (h is < 1 or > 4 || v is < 1 or > 4)
                throw new ImageDecodeException($"JPEG component sampling factors {h}x{v} are out of range.");
            if (segment[at + 2] > 3)
                throw new ImageDecodeException("JPEG component refers to a quantisation table above 3.");
            components[i] = new JpegComponent(segment[at], h, v, segment[at + 2]);
        }

        return new JpegFrame(width, height, marker is JpegMarker.Sof2 or JpegMarker.Sof10, marker is JpegMarker.Sof9 or JpegMarker.Sof10,
            segment[0], components, scale);
    }
}
