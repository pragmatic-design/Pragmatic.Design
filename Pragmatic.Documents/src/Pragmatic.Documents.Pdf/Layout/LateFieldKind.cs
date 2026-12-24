using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>What a late field shows once the document is complete.</summary>
internal enum LateFieldKind
{
    /// <summary>The number of the page the field is on.</summary>
    Page,

    /// <summary>The number of pages in the document.</summary>
    PageCount,

    /// <summary>The number of the page a destination is on: a table of contents entry.</summary>
    PageOf,
}
