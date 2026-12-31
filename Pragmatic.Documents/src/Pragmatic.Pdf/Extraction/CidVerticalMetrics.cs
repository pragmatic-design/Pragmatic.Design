using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     The <c>W2</c> array of a CIDFont (ISO 32000-1 §9.7.4.3): for single CIDs and CID ranges, the vertical advance w1 and
///     the position vector (vx, vy) from a glyph's horizontal origin to its vertical one, all in ems. Kept as the file states
///     them, as <see cref="CidWidths" /> keeps <c>W</c>.
/// </summary>
internal sealed class CidVerticalMetrics
{
    private readonly Dictionary<int, (double W1, double Vx, double Vy)> _single = [];
    private readonly List<(int First, int Last, double W1, double Vx, double Vy)> _ranges = [];

    public CidVerticalMetrics(PdfDocumentReader reader, PdfArray w2)
    {
        var i = 0;
        while (i < w2.Count)
        {
            if (reader.Resolve(w2[i]) is not PdfNumber first)
            {
                i++;
                continue;
            }

            if (i + 1 < w2.Count && reader.Resolve(w2[i + 1]) is PdfArray list)
            {
                for (var k = 0; k + 2 < list.Count; k += 3)
                {
                    if (reader.Resolve(list[k]) is PdfNumber w1 && reader.Resolve(list[k + 1]) is PdfNumber vx && reader.Resolve(list[k + 2]) is PdfNumber vy)
                        _single[(int)first.Value + k / 3] = (w1.Value / 1000, vx.Value / 1000, vy.Value / 1000);
                }

                i += 2;
            }
            else if (i + 4 < w2.Count && reader.Resolve(w2[i + 1]) is PdfNumber last && reader.Resolve(w2[i + 2]) is PdfNumber w1
                     && reader.Resolve(w2[i + 3]) is PdfNumber vx && reader.Resolve(w2[i + 4]) is PdfNumber vy)
            {
                _ranges.Add(((int)first.Value, (int)last.Value, w1.Value / 1000, vx.Value / 1000, vy.Value / 1000));
                i += 5;
            }
            else
            {
                break;
            }
        }
    }

    /// <summary>The metrics a CID is given, a single entry before a range and the last range that holds it; null when none names it.</summary>
    public (double W1, double Vx, double Vy)? Of(int cid)
    {
        if (_single.TryGetValue(cid, out var metrics))
            return metrics;
        for (var i = _ranges.Count - 1; i >= 0; i--)
        {
            var (first, last, w1, vx, vy) = _ranges[i];
            if (cid >= first && cid <= last)
                return (w1, vx, vy);
        }

        return null;
    }
}
