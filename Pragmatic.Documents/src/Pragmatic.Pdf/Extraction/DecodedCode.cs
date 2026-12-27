namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     One character code as shown: its text (empty when unknown), its advance in text space units (already divided by
///     1000, or through the Type 3 font matrix), and whether it is the single-byte code 32 that word spacing applies to.
/// </summary>
internal readonly record struct DecodedCode(string Text, double Width, bool IsWordSpace);
