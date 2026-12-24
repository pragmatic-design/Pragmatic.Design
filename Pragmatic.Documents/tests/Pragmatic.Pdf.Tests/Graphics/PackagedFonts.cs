using Pragmatic.Imaging.Codecs.Fonts;

namespace Pragmatic.Pdf.Tests.Graphics;

/// <summary>The Noto Sans faces the codecs package carries, so a test never depends on the fonts a machine has.</summary>
internal static class PackagedFonts
{
    public static TrueTypeFont Regular => Parse("NotoSans-Regular.ttf");

    public static TrueTypeFont Bold => Parse("NotoSans-Bold.ttf");

    private static TrueTypeFont Parse(string name)
    {
        using var stream = typeof(TrueTypeFont).Assembly.GetManifestResourceStream("Pragmatic.Imaging.Codecs.Fonts." + name)
                           ?? throw new InvalidOperationException($"The codecs package carries no {name}.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return TrueTypeFont.Parse(copy.ToArray());
    }
}
