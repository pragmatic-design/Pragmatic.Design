namespace Pragmatic.Persistence.DisplayNames;

/// <summary>A part of a pattern, in order: text written as it is, or a token the database replaces with the record's value.</summary>
/// <param name="IsToken">True for a token (<see cref="Value" /> is its name, without <c>@</c>), false for literal text.</param>
/// <param name="Value">The token's name, or the literal text.</param>
/// <remarks>Linked into Pragmatic.SourceGenerator as source, internal there, as <see cref="DisplayNamePatterns" /> is.</remarks>
#if PRAGMATIC_SOURCE_GENERATOR
internal
#else
public
#endif
    readonly record struct DisplayNamePart(bool IsToken, string Value);
