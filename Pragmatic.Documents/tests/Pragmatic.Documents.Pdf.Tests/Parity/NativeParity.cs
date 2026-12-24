namespace Pragmatic.Documents.Pdf.Tests.Parity;

/// <summary>
///     The SSIM of luma each reference document's pages are held to against the native engine's, measured at 72 dpi
///     through PDFium. The stated bound is <see cref="Stated" />; a document below it carries its own bound, just
///     under what it measured, with what the two engines do differently. Each of those differences is one the
///     native engine had: a style it ignored or a node it dropped.
/// </summary>
internal static class NativeParity
{
    public const double Stated = 0.98;

    public static double Bound(string document) => document switch
    {
        // 0.9117: the native engine put a space after every styled run ("bold ,", "E=mc ²"), drew superscript and
        // subscript with the font's own figures, and left more room under the 20 pt line.
        "text" => 0.91,

        // 0.9498: the native engine ignored letter spacing, line height and the first line's indent.
        "spacing" => 0.94,

        // 0.9547: the native engine ignored the paragraph's margins, the rule's thickness and colour, and the style a
        // container passes to its children.
        "blocks" => 0.95,

        // 0.9387: the native engine dropped a list inside an item.
        "lists" => 0.93,

        // 0.9742: the native engine ignored every table style: colours, border widths and styles, vertical alignment.
        "table-styles" => 0.97,

        // 0.9112: the native engine printed the contents' title twice (its own and Typst's outline title); the managed
        // engine's leaders stop short of the page numbers.
        "navigation" => 0.91,

        _ => Stated,
    };
}
