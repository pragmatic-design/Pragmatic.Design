namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     The text a page shows inside marked content, each piece with the MCID it is marked with, in content order: what a
///     structure element's text is assembled from, its MCIDs selecting the pieces. Text outside marked content, or inside an
///     artifact, is not kept.
/// </summary>
internal sealed class MarkedGlyphs
{
    private readonly List<PositionedText> _pieces = [];
    private readonly List<int> _mcids = [];

    public void Add(int mcid, in PositionedText piece)
    {
        _pieces.Add(piece);
        _mcids.Add(mcid);
    }

    /// <summary>Gives the assembler the pieces marked with one of <paramref name="mcids" />, in content order.</summary>
    public void AssembleInto(HashSet<int> mcids, TextAssembler assembler)
    {
        for (var i = 0; i < _pieces.Count; i++)
        {
            if (mcids.Contains(_mcids[i]))
                assembler.Add(_pieces[i]);
        }
    }
}
