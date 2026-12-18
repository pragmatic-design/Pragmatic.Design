namespace Pragmatic.Persistence.Sql.Functions;

/// <summary>How a display name token's value is written into the name.</summary>
/// <remarks>Linked into Pragmatic.SourceGenerator as source, internal there, as <see cref="SqlDisplayName" /> is.</remarks>
#if PRAGMATIC_SOURCE_GENERATOR
internal
#else
public
#endif
    enum SqlDisplayNameTokenKind
{
    /// <summary>A string: the column's text.</summary>
    Text,

    /// <summary>A <see cref="System.Guid" />: its text in lower case, whichever case the database writes it in.</summary>
    Guid,

    /// <summary>A number: its text as the database writes it.</summary>
    Number,

    /// <summary>A date or a date and time: <c>yyyy-MM-dd</c>.</summary>
    Date,

    /// <summary>A <c>LocalizedString</c> column: its text in the pattern's language, else in the default culture.</summary>
    Localized,

    /// <summary>A direct child collection: how many rows point at the record.</summary>
    Count,
}
