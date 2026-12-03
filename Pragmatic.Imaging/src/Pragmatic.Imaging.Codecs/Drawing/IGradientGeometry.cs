namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>Where along a gradient the centres of a row's pixels fall, before the spread: 0 where it starts, 1 where it ends.</summary>
internal interface IGradientGeometry
{
    void Positions(int y, int left, Span<float> into);
}
