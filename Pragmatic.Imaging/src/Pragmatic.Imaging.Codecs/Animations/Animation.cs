namespace Pragmatic.Imaging.Codecs.Animations;

/// <summary>
///     The frames of an animation, each the whole canvas as shown, and how many times the file asks for it to loop.
/// </summary>
public sealed class Animation : IDisposable
{
    private readonly AnimationFrame[] _frames;

    /// <param name="frames">At least one, all of one size; the animation owns them and disposes them.</param>
    /// <param name="loopCount">
    ///     The loop count as a file stores it: 0 loops forever, and null, a file with no loop count, plays once. GIF's
    ///     NETSCAPE2.0 extension counts the repeats after the first play, as browsers read it.
    /// </param>
    public Animation(IEnumerable<AnimationFrame> frames, int? loopCount)
    {
        ArgumentNullException.ThrowIfNull(frames);
        _frames = [.. frames];
        if (_frames.Length == 0)
            throw new ArgumentException("An animation has at least one frame.", nameof(frames));
        foreach (var frame in _frames)
        {
            ArgumentNullException.ThrowIfNull(frame, nameof(frames));
            if (frame.Image.Width != _frames[0].Image.Width || frame.Image.Height != _frames[0].Image.Height)
                throw new ArgumentException("Every frame of an animation is the size of the first.", nameof(frames));
        }

        if (loopCount < 0)
            throw new ArgumentOutOfRangeException(nameof(loopCount), loopCount, "A loop count is 0 (forever) or more.");
        LoopCount = loopCount;
    }

    public int Width => _frames[0].Image.Width;

    public int Height => _frames[0].Image.Height;

    public int? LoopCount { get; }

    public IReadOnlyList<AnimationFrame> Frames => _frames;

    public void Dispose()
    {
        foreach (var frame in _frames)
            frame.Dispose();
    }
}
