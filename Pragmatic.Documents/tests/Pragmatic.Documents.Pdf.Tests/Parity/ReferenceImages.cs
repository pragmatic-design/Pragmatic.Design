namespace Pragmatic.Documents.Pdf.Tests.Parity;

/// <summary>The image of the reference set: a PNG with an alpha channel, the low-level package's own fixture.</summary>
internal static class ReferenceImages
{
    private static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "References", "Images");

    public static PdfResources Resources => new() { ["png"] = File.ReadAllBytes(Path.Combine(Directory, "interlaced.png")) };
}
