namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>Receives a path's coverage one row at a time: from pixel <c>left</c> on, 0 for none to 1 for whole.</summary>
internal interface ICoverageSink
{
    void Row(int y, int left, ReadOnlySpan<float> coverage);
}
