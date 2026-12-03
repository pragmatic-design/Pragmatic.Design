namespace Pragmatic.Imaging.Codecs.Fonts;

/// <summary>A font file that cannot be read: not a font, or a table that contradicts the file.</summary>
internal sealed class FontFormatException : Exception
{
    public FontFormatException(string message)
        : base(message)
    {
    }
}
