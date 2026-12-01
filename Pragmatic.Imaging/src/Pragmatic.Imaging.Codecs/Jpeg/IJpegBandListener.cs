namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>
///     What the decoder tells about a banded frame (<see cref="JpegFrame.Banded" />) as its scan goes. Implemented by structs and
///     taken as a constrained generic, so the whole-image decode pays neither a call nor an allocation for it.
/// </summary>
internal interface IJpegBandListener
{
    /// <summary>Whether this decode wants the planes banded when the frame allows it.</summary>
    bool Bands { get; }

    /// <summary>The frame's planes are rings, allocated; the scan is about to start.</summary>
    void Begin(JpegFrame frame);

    /// <summary>Band <paramref name="band" /> has been decoded into its planes: the rows of every band before it are final.</summary>
    void Decoded(int band);
}
