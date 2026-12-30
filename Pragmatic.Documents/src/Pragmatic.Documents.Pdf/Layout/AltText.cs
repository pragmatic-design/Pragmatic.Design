using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     The images a PDF/UA file would draw without alternative text. It walks what the layout draws as blocks, where an image
///     becomes a Figure: a section's content, and the containers and bookmarks inside it, as <c>DocumentLayout.Block</c> does.
/// </summary>
internal static class AltText
{
    /// <summary>Refuses the first image with no alternative text, naming its source.</summary>
    public static void Check(IReadOnlyList<DocumentNode> nodes)
    {
        for (var i = 0; i < nodes.Count; i++)
        {
            switch (nodes[i])
            {
                case ImageNode image when string.IsNullOrWhiteSpace(image.Alt):
                    throw new PdfRenderException($"The image '{image.Source}' has no alternative text, which PDF/UA requires of every image: set its Alt.");
                case ContainerNode container:
                    Check(container.Children);
                    break;
                case BookmarkNode bookmark:
                    Check(bookmark.Children);
                    break;
            }
        }
    }
}
