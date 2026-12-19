namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;

/// <summary>How an import reads a cell as a member's type.</summary>
internal enum ImportValueKind
{
    /// <summary>A string, the cell's text trimmed.</summary>
    Text,

    /// <summary>A type with <c>IParsable&lt;T&gt;</c> (a number, a Guid, a date or a time, a bool), read in the invariant culture.</summary>
    Parsable,

    /// <summary>An enum, by one of its names and never by a number.</summary>
    Enum,
}
