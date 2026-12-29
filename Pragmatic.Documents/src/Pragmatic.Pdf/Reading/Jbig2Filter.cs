using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jbig2;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     JBIG2Decode (ISO 32000-1 §7.4.7): the page of an embedded JBIG2 stream, after the segments of its
///     <c>JBIG2Globals</c>, to one bit per sample, each row padded to a byte, 0 for black as the other one-bit images.
///     A stream cut short keeps the rows that decoded; one the decoder cannot read is an error that says why.
/// </summary>
internal static class Jbig2Filter
{
    public static byte[] Decode(ReadOnlyMemory<byte> data, PdfDictionary? parms, PdfReadBudget? budget)
    {
        // The parameters come resolved: a JBIG2Globals reference is the stream itself.
        var globals = parms?["JBIG2Globals"] is PdfStream stream ? stream.Decode() : default;
        // The decoder bounds pixels, the file bytes: a one-bit page of the limit's bytes has eight times as many pixels.
        var maxPixels = budget is null ? Jbig2Decoder.DefaultMaxPixels : Math.Min(budget.Limits.MaxDecodedLength, long.MaxValue / 8) * 8;
        Jbig2Bitmap page;
        try
        {
            // The page the stream declares is checked against the file's limit before it is allocated, as a limit and
            // not as damage; a striped page of unknown height grows within the decoder's own limit.
            if (budget is not null && Jbig2Decoder.PageSize(data, globals) is { } size && size.Height != uint.MaxValue)
                budget.CheckDecodedLength((size.Width + 7L) / 8 * size.Height);
            page = Jbig2Decoder.DecodeEmbedded(data, globals, maxPixels, budget is null ? null : budget.CheckTime);
        }
        catch (ImageDecodeException e)
        {
            throw new PdfReadException("JBIG2Decode: " + e.Message);
        }

        var stride = (page.Width + 7) / 8;
        budget?.CheckDecodedLength((long)stride * page.Height);
        var output = new byte[stride * page.Height];
        for (var y = 0; y < page.Height; y++)
        {
            var row = page.Row(y);
            var target = output.AsSpan(y * stride, stride);
            // JBIG2 has 1 for black; a PDF image has 0 for black unless its Decode array says otherwise.
            for (var i = 0; i < stride; i++)
                target[i] = (byte)~row[i];
        }

        return output;
    }
}
