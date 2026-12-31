namespace Pragmatic.Pdf;

/// <summary>
///     A run of characters on one baseline with no space and no gap between them, and the box around them. Its characters
///     are <see cref="CharacterCount" /> consecutive entries of <see cref="PdfPageText.Characters" /> from
///     <see cref="FirstCharacter" />.
/// </summary>
public readonly record struct PdfTextWord(string Text, PdfRectangle Box, int FirstCharacter, int CharacterCount);
