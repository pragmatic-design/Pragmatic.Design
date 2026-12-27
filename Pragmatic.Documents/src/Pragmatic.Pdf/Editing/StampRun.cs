using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Pdf.Editing;

/// <summary>Glyphs of one font, as a content stream shows them: subset ids, and the kerning after each in thousandths of the size.</summary>
internal sealed record StampRun(EmbeddedFont Font, ushort[] Glyphs, int[] Adjustments);
