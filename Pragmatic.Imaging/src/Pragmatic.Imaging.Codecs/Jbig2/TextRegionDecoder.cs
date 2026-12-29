namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     The text region decoding procedure (T.88 6.4.5): symbol instances placed strip by strip, each a symbol of the list
///     the region draws from, refined or not, combined into the region at the corner the region names.
/// </summary>
internal static class TextRegionDecoder
{
    /// <summary>
    ///     Decodes <paramref name="region" /> from <paramref name="values" />, its symbols from <paramref name="symbols" />;
    ///     a refined symbol is decoded in <paramref name="refinementContexts" />, which the caller keeps for the region.
    /// </summary>
    public static Jbig2Bitmap Decode(Jbig2TextRegion region, IReadOnlyList<Jbig2Bitmap> symbols, IJbig2TextValues values,
        byte[] refinementContexts, Jbig2Budget budget)
    {
        var bitmap = new Jbig2Bitmap(region.Width, region.Height, region.DefaultBlack);
        var strips = 1L << region.LogStrips;

        // 6.4.5 (2): the first DT gives the strip above the first one, -STRIPT strips up.
        var stripT = -(long)values.DeltaT() * strips;
        long firstS = 0;
        long instances = 0;
        while (instances < region.Instances)
        {
            stripT += values.DeltaT() * strips;
            var curS = 0L;
            var first = true;
            while (true)
            {
                if (first)
                {
                    firstS += values.FirstS();
                    curS = firstS;
                    first = false;
                }
                else
                {
                    if (!values.TryDeltaS(out var ds))
                        break;
                    curS += ds + region.DsOffset;
                }

                // A strip that goes on past the instances the region declares is past what any coder writes.
                if (instances == region.Instances)
                    return bitmap;

                var t = stripT + (strips == 1 ? 0 : values.CurrentT(region.LogStrips));
                var symbol = Symbol(region, symbols, values, refinementContexts, budget);
                budget.Spend(Math.Max(1L, (long)symbol.Width * symbol.Height));
                budget.Row();

                // 3c.vi: a corner on the far side of S places the symbol after the advance by its size.
                if (!region.Transposed && region.Corner is Jbig2ReferenceCorner.TopRight or Jbig2ReferenceCorner.BottomRight)
                    curS += symbol.Width - 1;
                else if (region.Transposed && region.Corner is Jbig2ReferenceCorner.BottomLeft or Jbig2ReferenceCorner.BottomRight)
                    curS += symbol.Height - 1;

                var (x, y) = Place(region, symbol, curS, t);
                bitmap.Compose(symbol, x, y, region.Combination);

                // 3c.x: a corner on the near side of S advances by the symbol's size after it is placed.
                if (!region.Transposed && region.Corner is Jbig2ReferenceCorner.TopLeft or Jbig2ReferenceCorner.BottomLeft)
                    curS += symbol.Width - 1;
                else if (region.Transposed && region.Corner is Jbig2ReferenceCorner.TopLeft or Jbig2ReferenceCorner.TopRight)
                    curS += symbol.Height - 1;
                instances++;
            }
        }

        return bitmap;
    }

    // 6.4.10 and 6.4.11: the symbol the identifier names, refined if the region says so.
    private static Jbig2Bitmap Symbol(Jbig2TextRegion region, IReadOnlyList<Jbig2Bitmap> symbols, IJbig2TextValues values,
        byte[] refinementContexts, Jbig2Budget budget)
    {
        var id = values.SymbolId();
        if ((uint)id >= (uint)symbols.Count)
            throw new ImageDecodeException($"JBIG2: a text region names symbol {id} of {symbols.Count}.");
        var symbol = symbols[id];
        if (!region.Refine || !values.Refined())
            return symbol;

        var (dw, dh, dx, dy, coder) = values.Refinement();
        var width = (long)symbol.Width + dw;
        var height = (long)symbol.Height + dh;
        if (width < 0 || height < 0)
            throw new ImageDecodeException($"JBIG2: a refined symbol of {width} x {height} pixels.");
        budget.CheckArea(width, height, "a refined symbol");
        var refined = RefinementRegionDecoder.Decode(coder, refinementContexts, (int)width, (int)height, region.RefinementTemplate, false,
            region.RefinementAdaptive, symbol, (dw >> 1) + dx, (dh >> 1) + dy, budget);
        values.EndRefinement();
        return refined;
    }

    // 3c.viii: where the symbol's top left goes, from the corner at (S, T), with S and T swapped in a transposed region.
    private static (long X, long Y) Place(Jbig2TextRegion region, Jbig2Bitmap symbol, long s, long t)
    {
        var (along, across) = region.Transposed ? (t, s) : (s, t);
        var right = region.Corner is Jbig2ReferenceCorner.TopRight or Jbig2ReferenceCorner.BottomRight;
        var bottom = region.Corner is Jbig2ReferenceCorner.BottomLeft or Jbig2ReferenceCorner.BottomRight;
        return (right ? along - symbol.Width + 1 : along, bottom ? across - symbol.Height + 1 : across);
    }
}
