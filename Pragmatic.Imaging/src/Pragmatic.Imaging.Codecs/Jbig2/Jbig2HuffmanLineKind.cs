namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>What a line of a Huffman table stands for (T.88 B.2).</summary>
internal enum Jbig2HuffmanLineKind
{
    Normal,
    Lower,
    Upper,
    OutOfBand,
}
