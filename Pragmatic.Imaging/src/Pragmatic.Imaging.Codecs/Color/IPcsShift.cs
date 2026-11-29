namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     The offset a matrix conversion adds to each linear channel, as a struct type argument: <see cref="NoShift" /> for
///     the default intent compiles to no addition at all, so the per-pixel loop of the common case is the one it was before
///     intents existed, and <see cref="Shift" /> for black-point compensation adds its three numbers.
/// </summary>
internal interface IPcsShift
{
    float Red(float value);

    float Green(float value);

    float Blue(float value);
}
