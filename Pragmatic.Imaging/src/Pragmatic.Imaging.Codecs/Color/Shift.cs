using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>An offset on each linear channel: black-point compensation's, after sRGB's matrix.</summary>
internal readonly struct Shift(float red, float green, float blue) : IPcsShift
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Red(float value) => value + red;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Green(float value) => value + green;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Blue(float value) => value + blue;
}
