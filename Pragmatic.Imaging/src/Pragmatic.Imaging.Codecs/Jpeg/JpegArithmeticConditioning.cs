namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>
///     What the DAC segments of an arithmetic-coded file say, per table (ITU T.81, B.2.4.3 and F.1.4.4): the bounds L and U that
///     sort a DC difference into the zero, small and large categories, and the index Kx above which an AC magnitude takes the
///     second set of contexts. Without a DAC, the defaults of F.1.4.4: L = 0, U = 1, Kx = 5.
/// </summary>
internal sealed class JpegArithmeticConditioning
{
    public byte[] DcLower { get; } = [0, 0, 0, 0];

    public byte[] DcUpper { get; } = [1, 1, 1, 1];

    public byte[] AcThreshold { get; } = [5, 5, 5, 5];

    public void Read(ReadOnlySpan<byte> segment)
    {
        if (segment.Length % 2 != 0)
            throw new ImageDecodeException("JPEG DAC segment has an odd length.");
        for (var at = 0; at < segment.Length; at += 2)
        {
            var kind = segment[at] >> 4;
            var id = segment[at] & 15;
            var value = segment[at + 1];
            if (id > 3)
                throw new ImageDecodeException("JPEG DAC segment refers to a table above 3.");
            if (kind == 0)
            {
                var lower = value & 15;
                var upper = value >> 4;
                if (lower > upper)
                    throw new ImageDecodeException("JPEG DAC segment has a DC lower bound above its upper bound.");
                DcLower[id] = (byte)lower;
                DcUpper[id] = (byte)upper;
            }
            else if (kind == 1)
            {
                if (value is < 1 or > 63)
                    throw new ImageDecodeException("JPEG DAC segment has an AC threshold outside 1 to 63.");
                AcThreshold[id] = value;
            }
            else
            {
                throw new ImageDecodeException("JPEG DAC segment has a table class other than DC or AC.");
            }
        }
    }
}
