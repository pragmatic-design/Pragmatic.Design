using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Structure;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The structure tree of a tagged file, the edits made counted: each element with its type, its standard type through
    ///     the role map, its entries, its children, the page content it owns with that content's text, and the annotations it
    ///     holds. A file with no tree gives an empty one. An element listed twice, or inside itself, is read once, where it is
    ///     first reached; elements nested deeper than <see cref="PdfReadLimits.MaxObjectDepth" /> fail the read.
    /// </summary>
    /// <remarks>
    ///     Content a marked-content reference places in a form XObject's own stream (<c>/Stm</c>) is not listed: its MCID
    ///     belongs to that stream, not to the page.
    /// </remarks>
    /// <returns>The tree, or the part of the file that could not be read.</returns>
    public Result<PdfStructureTree, PdfReadError> ReadStructure()
        => Guarded(() => StructureTreeReader.Read(new PdfEditSession(Current())));
}
