namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     The parameters of the text region decoding procedure (T.88 6.4.2, Table 9) that do not depend on how its values
///     are coded: the region's size, its symbol instances and how they are placed, and how a refined one is decoded.
/// </summary>
internal sealed record Jbig2TextRegion(
    int Width,
    int Height,
    long Instances,
    int LogStrips,
    Jbig2ReferenceCorner Corner,
    bool Transposed,
    Jbig2Combination Combination,
    bool DefaultBlack,
    int DsOffset,
    bool Refine,
    int RefinementTemplate,
    sbyte[] RefinementAdaptive);
