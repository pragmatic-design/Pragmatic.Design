namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;

/// <summary>A token a pattern may name, and where the database reads it: the generator's copy of <c>SqlDisplayNameToken</c>.</summary>
/// <param name="Name">The token without <c>@</c>: <c>Code</c>, <c>Category.Title</c>, <c>RoomTypes.Count</c>.</param>
/// <param name="Kind">The <c>SqlDisplayNameTokenKind</c> member's name.</param>
/// <param name="Column">The column read: the record's or the parent's; the record's key for a count, which reads none.</param>
/// <param name="Table">The parent's or the children's table; null for a column of the record.</param>
/// <param name="Key">The parent's column the foreign key points at; null otherwise.</param>
/// <param name="ForeignKey">The record's column pointing at the parent, or the children's column pointing at the record; null for the record's own.</param>
internal sealed record DisplayNameTokenModel(
    string Name,
    string Kind,
    DisplayNameColumn Column,
    DisplayNameColumn? Table = null,
    DisplayNameColumn? Key = null,
    DisplayNameColumn? ForeignKey = null);
