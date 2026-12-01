namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>The listener of a decode that keeps whole planes: it never bands, so it is never told anything.</summary>
internal readonly struct WholePlanes : IJpegBandListener
{
    public bool Bands => false;

    public void Begin(JpegFrame frame)
    {
    }

    public void Decoded(int band)
    {
    }
}
