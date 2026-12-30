using System.Numerics;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering;

internal sealed partial class ContentRenderer
{
    /// <summary>
    ///     Draws an annotation's appearance stream as a form XObject (ISO 32000-1 §12.5.5): through its own matrix, clipped to
    ///     its bounding box, with <paramref name="ctm" /> mapping the space it is placed in to the image.
    /// </summary>
    public void RenderAppearance(PdfStream form, PdfReference reference, Matrix3x2 ctm)
    {
        _state.Ctm = _baseCtm = ctm;
        try
        {
            DrawForm(form, reference, null, 0);
        }
        finally
        {
            ClipChain.ReleaseUpTo(_state.Clip, null);
            ReleaseScratch();
        }
    }
}
