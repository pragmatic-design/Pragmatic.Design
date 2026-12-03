namespace Pragmatic.Imaging.Codecs.Animations;

/// <summary>
///     One frame of an animation: the whole canvas as it is shown while the frame is, and for how long. A decoder composes
///     the frame over the ones before it, so <see cref="Image" /> needs nothing else to be shown or processed;
///     <see cref="Disposal" /> is what the file said, kept for a caller that wants to know.
/// </summary>
public sealed class AnimationFrame : IDisposable
{
    /// <param name="image">The canvas as shown; the frame owns it and disposes it.</param>
    /// <param name="delay">How long the frame is shown.</param>
    /// <param name="disposal">What the file said becomes of the frame's area after it.</param>
    public AnimationFrame(PixelBuffer image, TimeSpan delay, FrameDisposal disposal = FrameDisposal.None)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
        if (!Enum.IsDefined(disposal))
            throw new ArgumentOutOfRangeException(nameof(disposal), disposal, "Not a frame disposal.");
        Image = image;
        Delay = delay;
        Disposal = disposal;
    }

    public PixelBuffer Image { get; }

    public TimeSpan Delay { get; }

    public FrameDisposal Disposal { get; }

    public void Dispose() => Image.Dispose();
}
