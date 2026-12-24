using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     A field resolved at the end: its kind, for <see cref="LateFieldKind.PageOf" /> the index of the
///     heading it points at, and whether the value sits at the left of its room rather than the right.
/// </summary>
internal sealed record LateField(LateFieldKind Kind, int HeadingIndex = -1, bool AlignLeft = false);
