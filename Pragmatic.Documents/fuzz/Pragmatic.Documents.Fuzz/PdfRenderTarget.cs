using System.Diagnostics;
using Pragmatic.Pdf;

namespace Pragmatic.Documents.Fuzz;

/// <summary>
///     <see cref="PdfDocument.RenderPage(int, PdfPageRenderOptions?)" /> on the first pages of a file a user uploads, its
///     annotations drawn (#994).
/// </summary>
/// <remarks>
///     A page renders to pixels or to a <see cref="PdfReadError" />, a read limit gone past included: nothing is caught here,
///     so any exception is a crash. The limits give a file two seconds, and the renderer checks the clock as it goes: a file
///     that takes far longer is a finding too, since a hang is what the limit exists to rule out.
/// </remarks>
public static class PdfRenderTarget
{
    private const int Pages = 4;
    private static readonly TimeSpan Hang = TimeSpan.FromSeconds(10);

    private static readonly PdfOpenOptions Bounded = new()
    {
        Limits = new PdfReadLimits { Timeout = TimeSpan.FromSeconds(2), MaxDecodedLength = 64L * 1024 * 1024 },
    };

    private static readonly PdfPageRenderOptions Thumbnail = new() { Width = 96, Height = 96, Annotations = true };

    public static void Run(ReadOnlySpan<byte> data)
    {
        var clock = Stopwatch.StartNew();
        var opened = PdfDocument.Open(data.ToArray(), Bounded);
        if (!opened.TryGetValue(out var document))
            return;
        for (var page = 1; page <= Math.Min(document.PageCount, Pages); page++)
        {
            if (document.RenderPage(page, Thumbnail).TryGetValue(out var pixels))
                pixels.Dispose();
        }

        if (clock.Elapsed > Hang)
            throw new FuzzFinding($"The file took {clock.Elapsed.TotalSeconds:F1} s to open and draw, past a limit of two.");
    }
}
