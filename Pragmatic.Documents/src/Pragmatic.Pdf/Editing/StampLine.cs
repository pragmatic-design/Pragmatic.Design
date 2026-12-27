namespace Pragmatic.Pdf.Editing;

/// <summary>A line of a stamp's text, shaped: its runs in order and its width in points.</summary>
internal sealed record StampLine(List<StampRun> Runs, double Width);
