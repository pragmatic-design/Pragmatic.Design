using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     The <c>W</c> array of a CIDFont (ISO 32000-1 §9.7.4.3): widths of single CIDs and of CID ranges. Kept as the ranges the
///     file states, not expanded per CID, so a hostile array of wide ranges costs what it weighs and no more.
/// </summary>
internal sealed class CidWidths
{
    private readonly Dictionary<int, double> _single = [];
    private readonly List<(int First, int Last, double Width)> _ranges = [];

    public CidWidths(PdfDocumentReader reader, PdfArray w)
    {
        var i = 0;
        while (i < w.Count)
        {
            if (reader.Resolve(w[i]) is not PdfNumber first)
            {
                i++;
                continue;
            }

            if (i + 1 < w.Count && reader.Resolve(w[i + 1]) is PdfArray list)
            {
                for (var k = 0; k < list.Count; k++)
                {
                    if (reader.Resolve(list[k]) is PdfNumber width)
                        _single[(int)first.Value + k] = width.Value / 1000;
                }

                i += 2;
            }
            else if (i + 2 < w.Count && reader.Resolve(w[i + 1]) is PdfNumber last && reader.Resolve(w[i + 2]) is PdfNumber width)
            {
                _ranges.Add(((int)first.Value, (int)last.Value, width.Value / 1000));
                i += 3;
            }
            else
            {
                break;
            }
        }
    }

    /// <summary>
    ///     The width a CID is given: a width stated for it alone before one of a range, and the last of the ranges that hold
    ///     it (the array should not state a CID twice); null when none names it.
    /// </summary>
    public double? Of(int cid)
    {
        if (_single.TryGetValue(cid, out var width))
            return width;
        for (var i = _ranges.Count - 1; i >= 0; i--)
        {
            var (first, last, rangeWidth) = _ranges[i];
            if (cid >= first && cid <= last)
                return rangeWidth;
        }

        return null;
    }
}
