namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>How an open stroke, or a dash, ends.</summary>
public enum LineCap
{
    /// <summary>Square, at the end point.</summary>
    Butt,

    /// <summary>A half circle around the end point, of half the stroke's width.</summary>
    Round,

    /// <summary>Square, half the stroke's width past the end point.</summary>
    Square,
}
