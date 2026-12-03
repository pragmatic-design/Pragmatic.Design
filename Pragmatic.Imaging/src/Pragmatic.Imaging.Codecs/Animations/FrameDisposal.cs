namespace Pragmatic.Imaging.Codecs.Animations;

/// <summary>What a file says becomes of a frame's area once the frame has been shown.</summary>
public enum FrameDisposal
{
    /// <summary>The frame stays on the canvas, under the next; also what a file that names no disposal means.</summary>
    None = 0,

    /// <summary>The frame's area is cleared to transparent, as browsers clear it.</summary>
    Background = 1,

    /// <summary>The canvas goes back to what it was before the frame was drawn.</summary>
    Previous = 2,
}
