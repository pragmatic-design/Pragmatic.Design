namespace Pragmatic.Pdf.Extraction;

/// <summary>A piece of shown text in device space: where its baseline starts and ends, and how large the font is there.</summary>
internal readonly record struct PositionedText(string Text, double StartX, double StartY, double EndX, double EndY, double Size, bool IsWordSpace);
