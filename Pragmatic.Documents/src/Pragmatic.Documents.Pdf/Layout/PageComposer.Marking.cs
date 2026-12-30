using Pragmatic.Documents.Pdf.Layout.Tagging;

namespace Pragmatic.Documents.Pdf.Layout;

// Marked content (ISO 32000-1 §14.6, §14.8): everything painted is inside a sequence, content of the structure element the
// layout has open, or an artifact. A sequence stays open while what is painted next belongs to the same element, and is
// closed before a save or restore of the graphics state and before the page's stream ends, so sequences and states nest.
internal sealed partial class PageComposer
{
    private enum Marking
    {
        None,
        Content,
        Artifact,
    }

    private Marking _marking;

    // The element the open sequence belongs to, by its id: the tree reuses the object of an element once it is written.
    private int _marked;

    /// <summary>Opens a sequence for content of the current element, unless one is open for it already.</summary>
    private void MarkContent()
    {
        if (_tree.Artifact)
        {
            MarkArtifact();
            return;
        }

        var element = _tree.Current;
        if (_marking == Marking.Content && _marked == element.Id)
            return;
        EndMarking();
        _body.BeginMarkedContent(element.Type, _tree.Mark(element));
        _marking = Marking.Content;
        _marked = element.Id;
    }

    /// <summary>Opens an artifact, for what is drawn but is not content: frames, rules, borders, backgrounds.</summary>
    private void MarkArtifact()
    {
        if (_marking == Marking.Artifact)
            return;
        EndMarking();
        _body.BeginArtifact();
        _marking = Marking.Artifact;
    }

    private void EndMarking()
    {
        if (_marking == Marking.None)
            return;
        _body.EndMarkedContent();
        _marking = Marking.None;
        _marked = 0;
    }

    /// <summary>
    ///     Reserves an MCID on this page for content of the current element painted at the end, into the page's late stream; no
    ///     MCID (−1) when what is painted now is an artifact, and so will the value be.
    /// </summary>
    private (string Tag, int Mcid) ReserveMark()
    {
        if (_tree.Artifact)
            return ("", -1);
        var element = _tree.Current;
        return (element.Type, _tree.Mark(element));
    }
}
