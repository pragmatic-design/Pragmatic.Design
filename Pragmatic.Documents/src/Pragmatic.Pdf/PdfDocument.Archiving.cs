using Pragmatic.Pdf.Archive;
using Pragmatic.Pdf.Reading;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The document written again as a PDF/A-2b file (ISO 19005-2), as far as a conversion can take it: fonts it does not
    ///     embed are embedded from a metric-compatible substitute, an output intent and the XMP identification are added, the
    ///     information dictionary is brought in line with the XMP, scripts are removed and annotations are set to print. What
    ///     cannot be fixed (an encryption that cannot be removed, a font with no substitute, a colour space the intent cannot
    ///     read, an annotation with no appearance, an embedded file) is named in the report, and then no file is written.
    /// </summary>
    /// <remarks>
    ///     A substitute font is embedded whole, not as a subset, since the glyphs the pages use are not collected. The file is
    ///     rewritten, not updated, so a signature does not survive.
    /// </remarks>
    /// <param name="options">The output intent and the date; null for sRGB and the current time.</param>
    /// <returns>The report, with the file when nothing blocked it; or the part of the original that could not be read.</returns>
    public Result<PdfArchiveReport, PdfReadError> ConvertToPdfA2b(PdfArchiveOptions? options = null)
    {
        options ??= new PdfArchiveOptions();
        if (options.OutputIntent is { } intent)
        {
            if (intent.Profile is null || intent.Profile.Length < 128)
                throw new ArgumentException("The output intent's profile is not an ICC profile.", nameof(options));
            if (string.IsNullOrWhiteSpace(intent.Identifier))
                throw new ArgumentException("The output intent names no output condition: give its Identifier.", nameof(options));
        }

        return Guarded(() => PdfArchiveConverter.Convert(Current(), IsEncrypted, CanRemoveEncryption, options));
    }
}
