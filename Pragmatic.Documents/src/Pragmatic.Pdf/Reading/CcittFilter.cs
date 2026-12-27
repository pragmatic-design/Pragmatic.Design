using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Ccitt;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     CCITTFaxDecode (ISO 32000-1 §7.4.6): Group 3 and Group 4 fax data to one bit per sample, each row padded to a byte,
///     0 for black unless <c>BlackIs1</c>. Damaged data keeps the rows that decoded before it, as the other filters do.
/// </summary>
internal static class CcittFilter
{
    public static byte[] Decode(ReadOnlyMemory<byte> data, PdfDictionary? parms, PdfReadBudget? budget)
    {
        var k = IntegerOf(parms, "K", 0);
        var columns = IntegerOf(parms, "Columns", 1728);
        var rows = IntegerOf(parms, "Rows", 0);
        var byteAligned = parms?["EncodedByteAlign"] is PdfBoolean { Value: true };
        var blackIs1 = parms?["BlackIs1"] is PdfBoolean { Value: true };
        if (columns < 1)
            throw new PdfReadException($"CCITTFaxDecode: /Columns {columns} is not a width.");

        // The first row is checked against the limit before it is allocated: /Columns alone can ask for gigabytes.
        var rowLength = ((long)columns + 7) / 8;
        budget?.CheckDecodedLength(rowLength);
        var stride = (int)rowLength;
        var decoder = new CcittDecoder(data, columns, k, byteAligned);
        var row = new byte[stride];
        using var output = new MemoryStream(rows > 0 ? (int)Math.Min((long)rows * stride, 1 << 20) : stride * 16);
        while (rows <= 0 || output.Length < (long)rows * stride)
        {
            budget?.CheckDecodedLength(output.Length + stride);
            budget?.CheckTime();
            try
            {
                if (!decoder.ReadLine(row))
                    break;
            }
            catch (ImageDecodeException)
            {
                break; // a damaged line ends the image; the rows before it are what readers show too
            }

            if (!blackIs1)
            {
                for (var i = 0; i < row.Length; i++)
                    row[i] = (byte)~row[i];
            }

            output.Write(row);
        }

        return output.ToArray();
    }

    private static int IntegerOf(PdfDictionary? parms, string key, int fallback) => parms?[key] is PdfNumber number ? (int)Math.Clamp(number.Value, int.MinValue, int.MaxValue) : fallback;
}
