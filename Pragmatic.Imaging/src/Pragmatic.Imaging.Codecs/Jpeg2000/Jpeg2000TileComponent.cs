namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     One component of the tile (T.800 B.3): its rectangle on its own grid (Equation B-12), and its resolutions, each
///     with its subbands and code-blocks laid out from the coding style and quantization the header gives it.
/// </summary>
internal sealed class Jpeg2000TileComponent
{
    public Jpeg2000TileComponent(Jpeg2000Siz siz, int component, Jpeg2000CodingStyle style, Jpeg2000Quantization quantization)
    {
        Info = siz.Components[component];
        Style = style;
        Quantization = quantization;
        // One tile covers the image, so the tile-component is the component.
        long x0 = CeilDiv(siz.X0, Info.Dx), y0 = CeilDiv(siz.Y0, Info.Dy), x1 = CeilDiv(siz.X1, Info.Dx), y1 = CeilDiv(siz.Y1, Info.Dy);
        X0 = x0;
        Y0 = y0;
        Width = (int)(x1 - x0);
        Height = (int)(y1 - y0);

        var levels = style.Levels;
        Resolutions = new Jpeg2000Resolution[levels + 1];
        for (var r = 0; r <= levels; r++)
        {
            var scale = 1L << (levels - r);
            long rx0 = CeilDiv(x0, scale), ry0 = CeilDiv(y0, scale), rx1 = CeilDiv(x1, scale), ry1 = CeilDiv(y1, scale);
            int ppx = style.PrecinctWidthExponent(r), ppy = style.PrecinctHeightExponent(r);
            if (Precincts(rx0, rx1, ppx) > 1 || Precincts(ry0, ry1, ppy) > 1)
                throw new ImageDecodeException($"JPEG 2000: resolution {r} of component {component} has more than one precinct, which this decoder does not read yet.");

            // A code-block is no larger than the precinct, which a subband sees at half size above the lowest resolution (B.7).
            var cbw = Math.Max(0, Math.Min(style.CodeBlockWidthExponent, r == 0 ? ppx : ppx - 1));
            var cbh = Math.Max(0, Math.Min(style.CodeBlockHeightExponent, r == 0 ? ppy : ppy - 1));
            Jpeg2000Band[] bands;
            if (r == 0)
            {
                var (exponent, mantissa) = quantization.For(0, levels, levels);
                bands = [new Jpeg2000Band(Jpeg2000BandKind.LL, rx0, ry0, rx1, ry1, cbw, cbh, exponent, mantissa, 0, 0)];
            }
            else
            {
                var below = Resolutions[r - 1];
                var decompositions = levels - r + 1;
                bands = new Jpeg2000Band[3];
                for (var b = 0; b < 3; b++)
                {
                    var kind = (Jpeg2000BandKind)(b + 1);
                    int xob = kind is Jpeg2000BandKind.HL or Jpeg2000BandKind.HH ? 1 : 0, yob = kind is Jpeg2000BandKind.LH or Jpeg2000BandKind.HH ? 1 : 0;
                    // Equation B-15.
                    var bandScale = 1L << decompositions;
                    var half = 1L << (decompositions - 1);
                    var (exponent, mantissa) = quantization.For(1 + 3 * (r - 1) + b, decompositions, levels);
                    bands[b] = new Jpeg2000Band(kind, CeilDiv(x0 - xob * half, bandScale), CeilDiv(y0 - yob * half, bandScale),
                        CeilDiv(x1 - xob * half, bandScale), CeilDiv(y1 - yob * half, bandScale), cbw, cbh, exponent, mantissa,
                        xob * below.Width, yob * below.Height);
                }
            }

            Resolutions[r] = new Jpeg2000Resolution(rx0, ry0, rx1, ry1, bands);
        }
    }

    public Jpeg2000ComponentInfo Info { get; }
    public Jpeg2000CodingStyle Style { get; }
    public Jpeg2000Quantization Quantization { get; }
    public long X0 { get; }
    public long Y0 { get; }
    public int Width { get; }
    public int Height { get; }
    public Jpeg2000Resolution[] Resolutions { get; }

    // The smallest integer not below value / divisor, for a value that may be negative and a positive divisor.
    private static long CeilDiv(long value, long divisor) => value >= 0 ? (value + divisor - 1) / divisor : -(-value / divisor);

    private static long Precincts(long start, long end, int exponent) =>
        end <= start ? 0 : CeilDiv(end, 1L << exponent) - (start >> exponent);
}
