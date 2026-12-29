namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The significance and refinement passes over a raw segment, in the selective arithmetic coding bypass (D.6): the same
///     scan as the arithmetic passes, each decision and sign read as a bit.
/// </summary>
internal sealed partial class Jpeg2000BlockDecoder
{
    private void RawSignificance(Jpeg2000RawDecoder raw, int plane)
    {
        var oneAndHalf = (1 << plane) | (1 << (plane - 1));
        var words = _words;
        for (int y0 = 0, s = _stride + 1; y0 < _height; y0 += 4, s += _stride)
        {
            var rows = Math.Min(4, _height - y0);
            for (var x = 0; x < _width; x++)
            {
                var i = s + x;
                for (var r = 0; r < rows; r++)
                {
                    var w = words[i];
                    var window = (w >> (3 * r)) & (r == 3 ? _lastRowWindow : 0x1FF);
                    if ((window & Itself) != 0 || (window & AroundItself) == 0)
                        continue;
                    words[i] = w | (1u << (VisitedShift + r));
                    if (raw.ReadBit() == 1)
                        BecomeSignificant(ref words[i], r, (y0 + r) * _width + x, raw.ReadBit(), oneAndHalf);
                }
            }
        }
    }

    private void RawRefinement(Jpeg2000RawDecoder raw, int plane)
    {
        var half = 1 << (plane - 1);
        var words = _words;
        for (int y0 = 0, s = _stride + 1; y0 < _height; y0 += 4, s += _stride)
        {
            var rows = Math.Min(4, _height - y0);
            for (var x = 0; x < _width; x++)
            {
                var i = s + x;
                for (var r = 0; r < rows; r++)
                {
                    var w = words[i];
                    if ((w & (1u << (3 * r + 4))) == 0 || (w & (1u << (VisitedShift + r))) != 0)
                        continue;
                    var step = raw.ReadBit() == 1 ? half : -half;
                    ref var coefficient = ref _coefficients[(y0 + r) * _width + x];
                    coefficient += coefficient < 0 ? -step : step;
                    words[i] = w | (1u << (RefinedShift + r));
                }
            }
        }
    }
}
