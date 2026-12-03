namespace Pragmatic.Imaging.Codecs.Pnm;

/// <summary>
///     The header of a PBM, PGM or PPM file: its kind, its size and its maxval, and where the samples start. Comments run
///     from a <c>#</c> to the end of the line, between any two fields.
/// </summary>
internal readonly record struct PnmHeader(char Kind, int Width, int Height, int MaxValue, int DataOffset)
{
    /// <summary>Whether the samples are written as decimal text (P1, P2, P3) rather than as bytes.</summary>
    public bool Plain => Kind is '1' or '2' or '3';

    /// <summary>Whether the file is a bitmap (P1, P4), whose 1 is black.</summary>
    public bool Bitmap => Kind is '1' or '4';

    /// <summary>Samples a pixel: three for PPM, one otherwise.</summary>
    public int Channels => Kind is '3' or '6' ? 3 : 1;

    public static bool HasSignature(ReadOnlySpan<byte> data) =>
        data.Length >= 3 && data[0] == (byte)'P' && data[1] is >= (byte)'1' and <= (byte)'6' && IsSpace(data[2]);

    /// <exception cref="ImageDecodeException">The bytes are not a PNM header this decoder reads.</exception>
    public static PnmHeader Read(ReadOnlySpan<byte> data)
    {
        if (!HasSignature(data))
            throw new ImageDecodeException("PNM: the file does not start with P1 to P6 and a space.");
        var kind = (char)data[1];
        var at = 2;
        var width = Number(data, ref at, "width");
        var height = Number(data, ref at, "height");
        var max = kind is '1' or '4' ? 1 : Number(data, ref at, "maxval");
        if (width < 1 || height < 1)
            throw new ImageDecodeException("PNM: the image has no pixels.");
        if (max is < 1 or > 65535)
            throw new ImageDecodeException($"PNM: a maxval of {max} is outside 1 to 65,535.");
        // The binary samples start after exactly one whitespace byte; plain ones after any.
        if (kind is not ('1' or '2' or '3'))
        {
            if (at >= data.Length || !IsSpace(data[at]))
                throw new ImageDecodeException("PNM: the header does not end in a whitespace byte.");
            at++;
        }

        return new PnmHeader(kind, width, height, max, at);
    }

    /// <summary>The next decimal number of the header or of a plain raster, past whitespace and comments.</summary>
    public static int Number(ReadOnlySpan<byte> data, ref int at, string what)
    {
        SkipSpaceAndComments(data, ref at);
        if (at >= data.Length || data[at] is < (byte)'0' or > (byte)'9')
            throw new ImageDecodeException($"PNM: the {what} is missing.");
        long value = 0;
        while (at < data.Length && data[at] is >= (byte)'0' and <= (byte)'9')
        {
            value = value * 10 + (data[at++] - '0');
            if (value > int.MaxValue)
                throw new ImageDecodeException($"PNM: the {what} is too large.");
        }

        return (int)value;
    }

    public static void SkipSpaceAndComments(ReadOnlySpan<byte> data, ref int at)
    {
        while (at < data.Length)
        {
            if (IsSpace(data[at]))
            {
                at++;
            }
            else if (data[at] == (byte)'#')
            {
                while (at < data.Length && data[at] is not ((byte)'\n' or (byte)'\r'))
                    at++;
            }
            else
            {
                return;
            }
        }
    }

    private static bool IsSpace(byte value) => value is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r' or 0x0B or 0x0C;
}
