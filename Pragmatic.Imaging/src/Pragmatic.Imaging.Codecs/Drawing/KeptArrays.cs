namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>How a draw grows the arrays it keeps for the next draw on its thread, and which of them it lets go.</summary>
internal static class KeptArrays
{
    // An array grown past this many elements by one large draw is let go when it comes back, so a thread does not hold it.
    private const int MostKept = 1 << 16;

    /// <summary><paramref name="array" /> when it holds <paramref name="length" />, or a new one that does.</summary>
    public static T[] AtLeast<T>(T[] array, int length) => array.Length >= length ? array : new T[length];

    /// <summary><paramref name="array" />, or an empty one in its place when it is too large to keep.</summary>
    public static T[] Keepable<T>(T[] array) => array.Length > MostKept ? [] : array;
}
