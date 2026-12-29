namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     One component of one tile (T.800 B.3): its rectangle on its own grid (Equation B-12), and its resolutions, each with
///     its subbands, its precincts and their code-blocks, laid out from the coding style and quantization the tile gives it.
/// </summary>
internal sealed class Jpeg2000TileComponent
{
    /// <summary>
    ///     Lays out the component; <paramref name="parts" /> counts the precincts and code-blocks laid out so far in the tile
    ///     and is raised by this component's, refused before they are allocated once past <paramref name="maxParts" />.
    /// </summary>
    public Jpeg2000TileComponent(Jpeg2000Siz siz, (long X0, long Y0, long X1, long Y1) tile, int component, Jpeg2000CodingStyle style,
        Jpeg2000Quantization quantization, int roiShift, ref long parts, long maxParts)
    {
        Info = siz.Components[component];
        Style = style;
        Quantization = quantization;
        RoiShift = roiShift;
        long x0 = CeilDiv(tile.X0, Info.Dx), y0 = CeilDiv(tile.Y0, Info.Dy), x1 = CeilDiv(tile.X1, Info.Dx), y1 = CeilDiv(tile.Y1, Info.Dy);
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
            Jpeg2000Band[] bands;
            if (r == 0)
            {
                var (exponent, mantissa) = quantization.For(0, levels, levels);
                bands = [new Jpeg2000Band(Jpeg2000BandKind.LL, rx0, ry0, rx1, ry1, exponent, mantissa, 0, 0)];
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
                        CeilDiv(x1 - xob * half, bandScale), CeilDiv(y1 - yob * half, bandScale), exponent, mantissa,
                        xob * below.Width, yob * below.Height);
                }
            }

            Resolutions[r] = Lay(r, rx0, ry0, rx1, ry1, bands, ref parts, maxParts);
        }
    }

    public Jpeg2000ComponentInfo Info { get; }
    public Jpeg2000CodingStyle Style { get; }
    public Jpeg2000Quantization Quantization { get; }

    /// <summary>The bit-planes a region of interest is shifted up by (RGN), 0 without one.</summary>
    public int RoiShift { get; }

    public long X0 { get; }
    public long Y0 { get; }
    public int Width { get; }
    public int Height { get; }
    public Jpeg2000Resolution[] Resolutions { get; }

    // The precincts of a resolution, on a grid anchored at 0 (B.6), and the code-blocks of each, on a grid anchored at 0 within
    // the subband and cut by the precinct (B.7); a precinct sees a subband above the lowest resolution at half its size.
    private Jpeg2000Resolution Lay(int r, long rx0, long ry0, long rx1, long ry1, Jpeg2000Band[] bands, ref long parts, long maxParts)
    {
        int ppx = Style.PrecinctWidthExponent(r), ppy = Style.PrecinctHeightExponent(r);
        long startX = rx0 >> ppx << ppx, startY = ry0 >> ppy << ppy;
        long across = 0, down = 0;
        if (rx1 > rx0 && ry1 > ry0)
        {
            across = (CeilDiv(rx1, 1L << ppx) << ppx) - startX >> ppx;
            down = (CeilDiv(ry1, 1L << ppy) << ppy) - startY >> ppy;
        }

        Count(ref parts, across * down, maxParts);
        int groupX = r == 0 ? ppx : ppx - 1, groupY = r == 0 ? ppy : ppy - 1;
        long originX = r == 0 ? startX : (startX + 1) >> 1, originY = r == 0 ? startY : (startY + 1) >> 1;
        int cbw = Math.Min(Style.CodeBlockWidthExponent, groupX), cbh = Math.Min(Style.CodeBlockHeightExponent, groupY);

        var precincts = new Jpeg2000PrecinctBand[across * down][];
        for (var p = 0; p < precincts.Length; p++)
        {
            long gx0 = originX + p % across * (1L << groupX), gy0 = originY + p / across * (1L << groupY);
            precincts[p] = new Jpeg2000PrecinctBand[bands.Length];
            for (var b = 0; b < bands.Length; b++)
            {
                var band = bands[b];
                long px0 = Math.Max(gx0, band.X0), py0 = Math.Max(gy0, band.Y0);
                long px1 = Math.Min(gx0 + (1L << groupX), band.X1), py1 = Math.Min(gy0 + (1L << groupY), band.Y1);
                if (px1 <= px0 || py1 <= py0)
                {
                    precincts[p][b] = new Jpeg2000PrecinctBand(0, 0, []);
                    continue;
                }

                long firstX = px0 >> cbw << cbw, firstY = py0 >> cbh << cbh;
                var blocksAcross = (int)((CeilDiv(px1, 1L << cbw) << cbw) - firstX >> cbw);
                var blocksDown = (int)((CeilDiv(py1, 1L << cbh) << cbh) - firstY >> cbh);
                Count(ref parts, (long)blocksAcross * blocksDown, maxParts);
                var blocks = new Jpeg2000CodeBlock[blocksAcross * blocksDown];
                for (var j = 0; j < blocksDown; j++)
                {
                    for (var i = 0; i < blocksAcross; i++)
                    {
                        long bx0 = Math.Max(firstX + ((long)i << cbw), px0), by0 = Math.Max(firstY + ((long)j << cbh), py0);
                        long bx1 = Math.Min(firstX + ((long)(i + 1) << cbw), px1), by1 = Math.Min(firstY + ((long)(j + 1) << cbh), py1);
                        var block = new Jpeg2000CodeBlock((int)(bx0 - band.X0), (int)(by0 - band.Y0), (int)(bx1 - band.X0), (int)(by1 - band.Y0));
                        blocks[j * blocksAcross + i] = block;
                        band.CodeBlocks.Add(block);
                    }
                }

                precincts[p][b] = new Jpeg2000PrecinctBand(blocksAcross, blocksDown, blocks);
            }
        }

        return new Jpeg2000Resolution(rx0, ry0, rx1, ry1, bands, ppx, ppy, (int)across, (int)down, precincts);
    }

    private static void Count(ref long parts, long more, long maxParts)
    {
        parts += more;
        if (parts > maxParts)
            throw new ImageDecodeException($"JPEG 2000: a tile lays out more than the {maxParts} precincts and code-blocks its samples allow.");
    }

    // The smallest integer not below value / divisor, for a value that may be negative and a positive divisor.
    private static long CeilDiv(long value, long divisor) => value >= 0 ? (value + divisor - 1) / divisor : -(-value / divisor);
}
