using Pragmatic.Imaging.Codecs.Fonts;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>The fonts a render resolves families against when it is given none: the machine's, scanned once, and the packaged Noto Sans.</summary>
internal static class MachineFonts
{
    private static readonly Lazy<SystemFontCollection> Shared = new(() => SystemFontCollection.Current.With(PackagedFonts.Faces));

    public static SystemFontCollection WithPackaged => Shared.Value;
}
