namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>How a region is combined into the page, the values of a region segment's external combination operator (T.88 7.4.1.5).</summary>
internal enum Jbig2Combination
{
    Or = 0,
    And = 1,
    Xor = 2,
    Xnor = 3,
    Replace = 4,
}
