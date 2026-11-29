using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>No offset: the identity, which the JIT folds away in the specialised loop.</summary>
internal readonly struct NoShift : IPcsShift
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Red(float value) => value;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Green(float value) => value;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Blue(float value) => value;
}
