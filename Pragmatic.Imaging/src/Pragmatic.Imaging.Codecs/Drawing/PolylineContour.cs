namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>One polyline of a <see cref="PolylineSet" />: where its points start, how many there are, and whether it closes.</summary>
internal readonly record struct PolylineContour(int Start, int Count, bool Closed);
