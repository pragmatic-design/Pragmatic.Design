namespace Pragmatic.Imaging.Codecs.WebP;

/// <summary>One frame of a WebP file as its <c>ANMF</c> chunk gives it, or the whole image of a still one.</summary>
/// <param name="Layout">Where the frame's bitstream lies, and its offset on the canvas.</param>
/// <param name="Width">The frame's width.</param>
/// <param name="Height">The frame's height.</param>
/// <param name="Duration">How long the frame is shown, in milliseconds.</param>
/// <param name="DisposeToBackground">Whether the frame's area is cleared once it has been shown.</param>
/// <param name="Blend">Whether the frame is alpha-blended over the canvas, rather than written over it.</param>
internal readonly record struct WebPFrame(WebPLayout Layout, int Width, int Height, int Duration, bool DisposeToBackground, bool Blend);
