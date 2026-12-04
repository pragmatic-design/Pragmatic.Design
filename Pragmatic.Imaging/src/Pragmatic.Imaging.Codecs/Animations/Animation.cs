namespace Pragmatic.Imaging.Codecs.Animations;

/// <summary>
///     The frames of an animation, each the whole canvas as shown, and how many times it is played.
/// </summary>
public sealed class Animation : IDisposable
{
    /// <summary>The <see cref="PlayCount" /> of an animation that plays forever.</summary>
    public const int Forever = 0;

    private readonly AnimationFrame[] _frames;

    /// <param name="frames">At least one, all of one size; the animation owns them and disposes them.</param>
    /// <param name="playCount">
    ///     How many times the animation is played, the first included; <see cref="Forever" />, 0, for no end. Each format
    ///     stores it its own way, and its decoder and encoder translate: WebP and APNG store this number, a GIF's
    ///     NETSCAPE2.0 extension the repeats after the first play, as browsers read it, and a GIF without one plays once.
    /// </param>
    public Animation(IEnumerable<AnimationFrame> frames, int playCount)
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

        ArgumentOutOfRangeException.ThrowIfNegative(playCount);
        PlayCount = playCount;
    }

    public int Width => _frames[0].Image.Width;

    public int Height => _frames[0].Image.Height;

    /// <summary>How many times the animation is played, the first included; 0 (<see cref="Forever" />) for no end.</summary>
    public int PlayCount { get; }

    public IReadOnlyList<AnimationFrame> Frames => _frames;

    public void Dispose()
    {
        foreach (var frame in _frames)
            frame.Dispose();
    }
}
