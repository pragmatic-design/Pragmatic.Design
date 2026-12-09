namespace Pragmatic.Client.SourceGenerator.Templates;

/// <summary>One member of a client enum: its name, and for an option set the key it travels as.</summary>
internal sealed record ClientEnumMember(string Name, string? Key);
